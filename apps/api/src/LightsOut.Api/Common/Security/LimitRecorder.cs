using System.Diagnostics;
using System.Net;
using LightsOut.Api.Common.Logging;
using LightsOut.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Common.Security;

/// <summary>
/// Saves the records of reached limits, each with a database context of its own, because a limit lives
/// longer than a request and its refusal belongs to no other change.
/// </summary>
public sealed partial class LimitRecorder(
    IDbContextFactory<AppDbContext> databases,
    TimeProvider time,
    ILogger<LimitRecorder> logger)
{
    /// <summary>
    /// A failure is only logged, because the refusal matters more. It does not stop when the caller hangs
    /// up, who could otherwise prevent the record.
    /// </summary>
    internal async Task SaveAsync(IPAddress ipAddress, Guid? accountId)
    {
        try
        {
            await using var database = await databases.CreateDbContextAsync();
            new SecurityRecorder(database, time).Add(SecurityRecordType.LimitReached, ipAddress, accountId);
            await database.SaveChangesAsync();
        }
        catch (Exception reason)
        {
            LogNotSaved(RequestLog.Describe(reason), Activity.Current?.TraceId.ToString());
        }
    }

    [LoggerMessage(LogLevel.Error, "A reached limit could not be recorded, trace ID {traceId}: {errors}")]
    private partial void LogNotSaved(string errors, string? traceId);
}
