using PostTxHub.Worker.Publishing;

namespace PostTxHub.Worker;
using Microsoft.EntityFrameworkCore;
using Persistence;

public sealed class OutboxRelay(IServiceScopeFactory scopeFactory, ILogger<OutboxRelay> logger
,IOutboxMessagePublisher publisher ) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<PostTxHubDbContext>();

                var pending = await db.OutboxMessages
                    .Where(o => o.SentAt == null)
                    .OrderBy(o => o.CreatedAt)
                    .Take(20)
                    .ToListAsync(stoppingToken);

                if (pending.Count > 0)
                {
                    foreach (var row in pending)
                    { 
                      await publisher.PublishAsync(row,  stoppingToken);
                      row.SentAt = DateTimeOffset.UtcNow;
                      await db.SaveChangesAsync(stoppingToken);
                      
                    }
                    logger.LogInformation("Outbox: {Count} were sent.", pending.Count);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Outbox relay pass failed.Trying again next tick.");
            }
        }
    }

}