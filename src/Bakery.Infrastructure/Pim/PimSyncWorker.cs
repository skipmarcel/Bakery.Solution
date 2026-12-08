using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bakery.Infrastructure.Pim;

/// <summary>
/// Runs an incremental PIM sync on a timer while the app is running
/// (Pim:SyncIntervalMinutes; 0 disables it).
/// </summary>
public class PimSyncWorker(IServiceScopeFactory scopes, IOptions<PimOptions> options, ILogger<PimSyncWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var minutes = options.Value.SyncIntervalMinutes;
        if (minutes <= 0)
        {
            logger.LogInformation("Scheduled PIM sync is off (Pim:SyncIntervalMinutes = 0)");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes));
        do
        {
            try
            {
                // A background service lives for the whole app, but ProductSyncService uses a
                // DbContext, which must be short-lived. So each run gets its own DI scope.
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ProductSyncService>().SyncAsync(fullSync: false, stoppingToken);
            }
            catch (SyncAlreadyRunningException)
            {
                logger.LogInformation("Skipping scheduled PIM sync: one is already running");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Never let one failed run kill the worker; try again next tick.
                logger.LogError(ex, "Scheduled PIM sync failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
