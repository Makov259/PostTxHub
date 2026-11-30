namespace PostTxHub.Worker;

using Microsoft.EntityFrameworkCore;
using PostTxHub.Worker.Persistence;

public sealed class OutboxRelay(IServiceScopeFactory scopeFactory, ILogger<OutboxRelay> logger) : BackgroundService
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
                    logger.LogInformation("Outbox: {Count} waiting to be sent.", pending.Count);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Outbox relay pass failed.Trying again next tick.");
            }
        }
    }

}