using System.Text;
using PostTxHub.Worker.Persistence;
using RabbitMQ.Client;
using PostTxHub.Messaging;
namespace PostTxHub.Worker.Publishing;

public class RabbitMqOutboxMessagePublisher(IConnection connection) : IOutboxMessagePublisher
{
  
  private static readonly CreateChannelOptions ChannelOptions = new(
    publisherConfirmationsEnabled: true,
    publisherConfirmationTrackingEnabled: true
    );

  
  public async Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
  {
    await using var channel = await connection.CreateChannelAsync(ChannelOptions,cancellationToken);
    var body = Encoding.UTF8.GetBytes(message.Payload);

    var properties = new BasicProperties
    {
      Persistent = true,
      ContentType = "application/json",
      MessageId = message.Id.ToString(),
      Type = message.Type
    };
    var routingKey = "";

  await channel.BasicPublishAsync(
            exchange: RabbitMqTopology.ProcessedExchange,
            routingKey: routingKey,
            mandatory: true,
            basicProperties: properties,
            body: body,
            
            cancellationToken: cancellationToken);
    }

}