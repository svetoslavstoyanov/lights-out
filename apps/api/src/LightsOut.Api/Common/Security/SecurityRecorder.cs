using System.Diagnostics;
using System.Net;
using LightsOut.Api.Common.Logging;
using LightsOut.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Common.Security;

/// <summary>Writes the security records. No other code makes one.</summary>
public sealed partial class SecurityRecorder(
    IDbContextFactory<AppDbContext> databases,
    TimeProvider time,
    ILogger<SecurityRecorder> logger)
{
    /// <summary>Adds a record that the caller saves together with its own changes.</summary>
    public void Add(AppDbContext database, SecurityRecordType type, IPAddress ipAddress, Guid? accountId = null) =>
        database.SecurityRecords.Add(new SecurityRecord
        {
            Type = type,
            At = time.GetUtcNow(),
            IpAddress = ipAddress,
            AccountId = accountId,
        });

    /// <summary>
    /// Saves a record of a reached limit. A failure is only logged, because the refusal matters more.
    /// It does not stop when the caller hangs up, who could otherwise prevent the record.
    /// </summary>
    internal async Task SaveLimitReachedAsync(IPAddress ipAddress, Guid? accountId)
    {
        try
        {
            await using var database = await databases.CreateDbContextAsync();
            Add(database, SecurityRecordType.LimitReached, ipAddress, accountId);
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
