using PostTxHub.Worker.Persistence;
namespace PostTxHub.Worker.Publishing;

public interface IOutboxMessagePublisher
{
    Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken);

}