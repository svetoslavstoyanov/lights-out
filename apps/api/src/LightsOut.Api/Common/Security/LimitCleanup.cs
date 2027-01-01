using LightsOut.Api.Common.Logging;

namespace LightsOut.Api.Common.Security;

/// <summary>
/// Removes what has left the window of its limit, every minute. The privacy policy says that these
/// counts last about an hour, and without this they would stay until the next request.
/// </summary>
public sealed partial class LimitCleanup(Limits limits, TimeProvider time, ILogger<LimitCleanup> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                limits.RemoveOld();
            }
            catch (Exception reason)
            {
                // It would otherwise end the whole API.
                LogNotFinished(RequestLog.Describe(reason));
            }
        }
    }

    [LoggerMessage(LogLevel.Error, "The cleanup of the limits did not finish, the next one is in a minute: {errors}")]
    private partial void LogNotFinished(string errors);
}
