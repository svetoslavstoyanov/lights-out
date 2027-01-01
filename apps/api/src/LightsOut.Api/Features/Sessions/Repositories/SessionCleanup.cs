using LightsOut.Api.Common.Cleanup;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Services;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Sessions.Repositories;

/// <summary>Deletes sessions that have ended, and login attempts that count no more.</summary>
public sealed class SessionCleanup(IDbContextFactory<AppDbContext> databases) : ICleanup
{
    public async Task DeleteOldAsync(DateTimeOffset now, CancellationToken cancel)
    {
        await using var database = await databases.CreateDbContextAsync(cancel);

        // Leaves sessions that someone changes or deletes right now for the next run. A password reset or
        // change deletes several too, and in another order the two would wait for each other.
        var lastLong = now - SessionService.IdleTime(stayLoggedIn: true);
        var lastShort = now - SessionService.IdleTime(stayLoggedIn: false);
        await database.Database.ExecuteSqlAsync($"""
            DELETE FROM "Sessions" WHERE "KeyHash" IN
                (SELECT "KeyHash" FROM "Sessions"
                WHERE "LastActivityAt" <= CASE WHEN "StayLoggedIn" THEN {lastLong} ELSE {lastShort} END
                FOR UPDATE SKIP LOCKED)
            """, cancel);

        var firstAttempt = now - LoginLock.Period;
        await database.LoginAttempts
            .Where(one => (one.LockedUntil == null || one.LockedUntil <= now) && !one.Attempts.Any(at => at > firstAttempt))
            .ExecuteDeleteAsync(cancel);
    }
}
