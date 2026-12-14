# PostTxHub

![CI](https://github.com/Makov259/PostTxHub/actions/workflows/ci.yml/badge.svg)

A post-transaction processing hub: the back-office part of a bank that receives
already-approved card payments, transfers and refunds from other systems and makes
sure each one is processed exactly once, never lost, and announced to the rest of the bank.

## Stack
ASP.NET Core (.NET 10) · RabbitMQ · PostgreSQL · EF Core · Docker Compose · xUnit · GitHub Actions

## How it works
1. `POST /transactions` validates the transaction, gives it an ID and returns `202 Accepted`.
2. The Api publishes it to the `transactions` exchange (persistent message, publisher confirms),
   which routes it to the `transactions.received` queue.
3. A separate **Worker** consumes the queue with manual acks.
4. In **one database transaction**, the Worker saves the transaction and a
   `TransactionProcessed` event into an **outbox table**. It acks only after the commit,
   so a message never leaves the queue before it's safely stored.
5. Temporary failures wait in retry queues (1s, 5s, 30s) and come back. Anything that
   can't be processed ends up in `transactions.dead`, never silently dropped.
6. An **outbox relay** inside the Worker publishes waiting events to the
   `transactions.processed` fanout exchange, with publisher confirms, and marks them sent.
   Every listener binds its own queue; today that's `transactions.processed.audit`.

## Reliability (tested)
- **Worker crash between save and ack:** the message is redelivered and recognized as a
  duplicate through its primary key, so it's never lost and never saved twice.
- **Worker crash between save and publish:** the event waits in the outbox and is
  published after restart. Tested by killing the Worker right before the publish.
- **Client retries:** a unique `ExternalId` means the same payment sent twice is saved once,
  with one event. Same `ExternalId` with different data is rejected as a conflict.
- **Postgres down:** the message retries after 1s, 5s and 30s without blocking the worker,
  and is saved as soon as the database is back.
- **Dead-letter queue:** broken messages, conflicts and messages out of retries land in
  `transactions.dead` for a human to inspect.

## Run it
Needs only **Git** and **Docker Desktop**.

```bash
git clone https://github.com/Makov259/PostTxHub.git
cd PostTxHub
docker compose up -d --build
```

This starts Postgres, RabbitMQ, the Api and the Worker, in the right order (healthchecks).
The Worker creates the database tables itself on startup.

Send a transaction:
```bash
curl -X POST http://localhost:8080/transactions \
  -H "Content-Type: application/json" \
  -d '{"externalId":"demo-1","type":"Card","amount":49.99,"currency":"EUR","accountId":"BG80BNBG96611020345678"}'
```

Watch it go through:
```bash
docker compose logs worker
```
You should see `Saved ...` and then `Outbox: 1 were sent.`

- RabbitMQ dashboard: http://localhost:15672 (posttx / posttx_dev)
- Stop everything: `docker compose down` (add `-v` to also delete the data)

### Run the tests
Needs the .NET 10 SDK.
```bash
dotnet test
```
GitHub Actions runs the same build and tests on every push.

### Develop locally (Rider / Visual Studio)
Start only the infrastructure, then run the apps from the IDE:
```bash
docker compose up -d postgres rabbitmq
```
Requests for this setup are in `src/PostTxHub.Api/PostTxHub.Api.http` (port 5044).

## Project structure
- `src/PostTxHub.Api`: HTTP endpoint, validation, publishing
- `src/PostTxHub.Worker`: consumer, outbox relay, EF Core, migrations
- `src/PostTxHub.Contracts`: the message shapes shared by both apps
- `src/PostTxHub.Messaging`: shared RabbitMQ settings and topology
- `tests/PostTxHub.UnitTests`: xUnit tests
- `.github/workflows/ci.yml`: build and test on every push

## Design decisions
- [ADR-001: Use a message broker](docs/adr/0001-use-message-broker.md)
- [ADR-002: RabbitMQ instead of Kafka](docs/adr/0002-rabbitmq-over-kafka.md)
- [ADR-003: Ack only after the database commit](docs/adr/0003-ack-after-commit.md)
- [ADR-004: Catch client duplicates with a unique ExternalId](docs/adr/0004-idempotency-external-id.md)
- [ADR-005: Retry with growing delays, then a dead-letter queue](docs/adr/0005-retries-and-dead-letter-queue.md)
- [ADR-006: Transactional outbox for the "transaction processed" event](docs/adr/0006-transactional-outbox.md)

## Roadmap
Routing by transaction type, XML input, integration tests with real Postgres and RabbitMQ
(Testcontainers), structured logs and correlation IDs, and a "how this would look in Kafka" section.
