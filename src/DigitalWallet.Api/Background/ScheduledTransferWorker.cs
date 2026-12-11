using DigitalWallet.Application.Services;

namespace DigitalWallet.Api.Background;

/// <summary>
/// Runs inside the API process: once a minute, sends every scheduled transfer that is due.
///
/// A BackgroundService is a singleton, but our services (DbContext, repositories) are "scoped"
/// (one per request). So each tick creates its own scope - like a fake request - and disposes it after.
/// </summary>
public sealed class ScheduledTransferWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider time,
    ILogger<ScheduledTransferWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);

        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<ScheduledTransferService>();

                var sent = await service.RunDueAsync(time.GetUtcNow().UtcDateTime, stoppingToken);
                if (sent > 0)
                    logger.LogInformation("Scheduled transfers sent: {Count}", sent);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break; // the API is shutting down
            }
            catch (Exception ex)
            {
                // e.g. the database is briefly down. Log it and try again next minute;
                // never let one bad tick kill the worker.
                logger.LogError(ex, "Scheduled transfer run failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
