using LightsOut.Api.Data;
using LightsOut.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Cleanup;

/// <summary>
/// Deletes what is listed under "Cleaning up" in data-model.md. Every deletion is one statement with
/// its condition, so a row that changes at the same moment is checked again and stays if it is no
/// longer old.
/// </summary>
public sealed class CleanupService(IDbContextFactory<AppDbContext> databases, TimeProvider time)
{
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

        await database.EmailLinks.Where(link => link.ExpiresAt <= lastWeek).ExecuteDeleteAsync(cancel);

        var firstAttempt = now - LoginLock.Period;
        await database.LoginAttempts
            .Where(one => (one.LockedUntil == null || one.LockedUntil <= now) && !one.Attempts.Any(at => at > firstAttempt))
            .ExecuteDeleteAsync(cancel);

        var firstRecord = now - TimeSpan.FromDays(90);
        await database.SecurityRecords.Where(one => one.At <= firstRecord).ExecuteDeleteAsync(cancel);
    }
}
