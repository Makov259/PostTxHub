# ADR-006: Transactional outbox for the "transaction processed" event

## Status
Accepted

## Context
After the Worker saves a transaction, the rest of the bank needs to hear about it:
a ledger, notifications, and later TicketFlow. So the Worker gets a second job:
**save to Postgres, then publish a `TransactionProcessed` event to RabbitMQ.**

Postgres and RabbitMQ are two separate systems. No single commit covers both.
That creates a gap:

1. The Worker saves the transaction. The commit succeeds.
2. The Worker crashes before publishing the event.
3. No ack was sent, so RabbitMQ redelivers the incoming message (ADR-003).
4. The save hits `PK_Transactions`, and the duplicate handler acks it as "already saved".
5. The event is **never published**, and nothing will ever retry it.

The ack protects the **incoming** message. It does not protect the **outgoing** event.

The Api does not have this problem. It writes nothing to the database: it only
publishes, waits for the publisher confirm, and returns 202. If the publish fails,
the client gets an error and retries, and ADR-004 catches the duplicate.

## Options considered
1. **Publish right after the save.** Simple, but a crash between the two loses the event.
2. **Publish before the save.** A crash or a failed save announces a transaction
   that does not exist.
3. **Outbox in the Api.** The Api would need its own database access, and two
   services would write to the same tables. It solves a problem the Api does not have.
4. **Outbox in the Worker.** Save the event in the same database transaction as
   the transaction itself, and publish it separately.
5. **Change data capture (for example Debezium).** Reads the database log and publishes
   changes. Powerful, but a whole extra system to run for one event.

## Decision
Option 4.

**The outbox table:** `OutboxMessages` with `Id`, `Type`, `Payload` (JSON text),
`CreatedAt` and `SentAt`. An empty `SentAt` means "not sent yet". An index on
`SentAt` keeps the "what is waiting?" query fast.

**Writing it (TransactionConsumer):**
1. Add the `TransactionEntity`.
2. Build a `TransactionProcessed` record (Contracts project) and add an `OutboxMessage`
   with it as JSON. `AccountId` is left out on purpose: an event carries only what
   listeners need.
3. Call `SaveChangesAsync` **once**. EF sends both inserts in one database transaction,
   so both rows are saved or neither is.
4. Ack the incoming message only after that commit (unchanged from ADR-003).

**Sending it (OutboxRelay, a background service in the Worker):**
1. Every second, read up to 20 rows where `SentAt` is empty, oldest first.
2. For each row, publish the `Payload` to the `transactions.processed` fanout exchange,
   persistent, with publisher confirms and `mandatory: true`. `MessageId` is the outbox
   row's `Id`, and `Type` is `TransactionProcessed`.
3. Only after RabbitMQ confirms, set `SentAt` and save. One save per row.
4. Any error is logged, and the row is tried again on the next tick.

**Publish first, mark sent second.** A crash in between sends the event twice.
The other order could mark an event as sent that never went out. "Maybe twice"
beats "maybe never".

**Fanout exchange.** Every queue bound to `transactions.processed` gets its own copy.
`transactions.processed.audit` is the first listener. A new listener only needs to
bind its own queue: no change to the Worker.

**Verified by tests:**
- Same POST sent twice: one transaction row, one outbox row. The duplicate's outbox
  row is rolled back together with its transaction.
- Worker killed at a breakpoint right before the publish: the transaction and the
  outbox row were saved, `SentAt` stayed empty, and the audit queue did not change.
  After restart the event was published, `SentAt` was filled in, and the audit queue
  went from 2 to 3 messages.
- Fresh clone plus `docker compose up`: a POST ends with "Saved" and "Outbox: 1 were sent".

## Consequences
**Good:**
- No event is lost, whatever moment the Worker crashes.
- An event exists only if its transaction was saved, and the other way round.
- Listeners are decoupled: they bind a queue to the fanout exchange and never
  talk to the Worker.

**Bad / trade-offs:**
- At-least-once delivery: an event can arrive twice. Listeners must deduplicate by `MessageId`.
- Events go out with up to about one second of delay.
- The relay queries the database every second, even when nothing is waiting.
- Only one Worker instance may run the relay. Two relays could pick up the same rows
  and both send them. Scaling out would need row locking (`FOR UPDATE SKIP LOCKED`).
- The outbox table grows forever. Old sent rows should be cleaned up by a later job.
- The publisher opens a new channel for every event: simple and safe, but slower under heavy load.
