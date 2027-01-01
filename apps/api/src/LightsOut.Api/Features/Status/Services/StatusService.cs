using System.Diagnostics;
using LightsOut.Api.Common.Logging;
using LightsOut.Api.Common.Settings;
using LightsOut.Api.Features.Status.Repositories;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Features.Status.Services;

public sealed partial class StatusService(
    IStatusRepository repository,
    IOptions<ApiSettings> settings,
    TimeProvider time,
    ILogger<StatusService> logger) : IStatusService
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    public async Task<StatusReport> GetReportAsync()
    {
        var database = await CheckDatabaseAsync();
        return new StatusReport(ComponentState.Ok, database, settings.Value.AppVersion, time.GetUtcNow());
    }

    /// <summary>Whether the database answers a simple query in time.</summary>
    private async Task<ComponentState> CheckDatabaseAsync()
    {
        using var limit = new CancellationTokenSource(Limit, time);
        try
        {
            // The token alone is not enough: Npgsql waits up to 15 seconds for a database that
            // accepts the connection and is silent. The query is then left to end by itself.
            // On a thread of its own, because the first use of the database blocks while it is
            // prepared, and that counts for the limit too.
            var query = Task.Run(() => repository.QueryAsync(limit.Token));
            // Reads a failure that comes after the limit, when nothing waits for the query any more.
            _ = query.ContinueWith(
                static failed => failed.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
            await query.WaitAsync(Limit, time);
            return ComponentState.Ok;
        }
        catch (Exception reason)
        {
            // Whatever it is, the database cannot be used. Only the log says why.
            LogUnavailable(RequestLog.Describe(reason), Activity.Current?.TraceId.ToString());
            return ComponentState.Unavailable;
        }
    }

    [LoggerMessage(LogLevel.Warning, "The database is unavailable, trace ID {traceId}: {errors}")]
    private partial void LogUnavailable(string errors, string? traceId);
}
