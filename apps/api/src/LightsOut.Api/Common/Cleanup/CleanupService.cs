using LightsOut.Api.Common.Logging;

namespace LightsOut.Api.Common.Cleanup;

/// <summary>
/// Deletes what is listed under "Cleaning up" in data-model.md, at the start and then every hour. The
/// cleanups run one after the other in the order of Program.cs, and after a failure the rest waits for
/// the next run.
/// </summary>
public sealed partial class CleanupService(
    IEnumerable<ICleanup> cleanups, TimeProvider time, ILogger<CleanupService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // An hour that ends during a run is not lost.
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), time);
        do
        {
            try
            {
                await DeleteOldAsync(stoppingToken);
            }
            catch (Exception reason)
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    return;
                }

                LogNotFinished(RequestLog.Describe(reason));
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task DeleteOldAsync(CancellationToken cancel)
    {
        var now = time.GetUtcNow();
        foreach (var cleanup in cleanups)
        {
            await cleanup.DeleteOldAsync(now, cancel);
        }
    }

    [LoggerMessage(LogLevel.Error, "The cleanup did not finish, the next one is in an hour: {errors}")]
    private partial void LogNotFinished(string errors);
}
