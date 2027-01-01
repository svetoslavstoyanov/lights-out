using LightsOut.Api.Common.Logging;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Services;
using LightsOut.Api.Sessions;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Common.Cleanup;

/// <summary>
/// Deletes what is listed under "Cleaning up" in data-model.md, at the start and then every hour. Every
/// deletion is one statement with its condition, so a row that changes at the same moment is checked
/// again and stays if it is no longer old.
/// </summary>
public sealed partial class CleanupService(
    IDbContextFactory<AppDbContext> databases, TimeProvider time, ILogger<CleanupService> logger)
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
        var lastWeek = now - TimeSpan.FromDays(7);
        await using var database = await databases.CreateDbContextAsync(cancel);

        // Both or none, because a name that is free earlier than the other kind would show whether its
        // address has a confirmed account.
        await database.Database.ExecuteSqlAsync($"""
            WITH "Names" AS (DELETE FROM "ReservedNames" WHERE "ReservedAt" <= {lastWeek})
            DELETE FROM "Accounts" WHERE NOT "EmailConfirmed" AND "SignedUpAt" <= {lastWeek}
            """, cancel);

        // Leaves links that someone changes right now for the next run. A sign-up changes several links
        // too, and in another order the two would wait for each other.
        await database.Database.ExecuteSqlAsync($"""
            DELETE FROM "EmailLinks" WHERE "Id" IN
                (SELECT "Id" FROM "EmailLinks" WHERE "ExpiresAt" <= {lastWeek} FOR UPDATE SKIP LOCKED)
            """, cancel);

        await SessionStore.DeleteEndedAsync(database, now, cancel);

        var firstAttempt = now - LoginLock.Period;
        await database.LoginAttempts
            .Where(one => (one.LockedUntil == null || one.LockedUntil <= now) && !one.Attempts.Any(at => at > firstAttempt))
            .ExecuteDeleteAsync(cancel);

        var lastMonth = now - TimeSpan.FromDays(30);
        await database.DeletedAccounts.Where(one => one.DeletedAt <= lastMonth).ExecuteDeleteAsync(cancel);

        var firstRecord = now - TimeSpan.FromDays(90);

        // Leaves records that someone changes right now for the next run, as with the links. The deletion
        // of an account changes several.
        await database.Database.ExecuteSqlAsync($"""
            DELETE FROM "SecurityRecords" WHERE "Id" IN
                (SELECT "Id" FROM "SecurityRecords" WHERE "At" <= {firstRecord} FOR UPDATE SKIP LOCKED)
            """, cancel);
    }

    [LoggerMessage(LogLevel.Error, "The cleanup did not finish, the next one is in an hour: {errors}")]
    private partial void LogNotFinished(string errors);
}
