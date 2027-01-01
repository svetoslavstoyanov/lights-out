using LightsOut.Api.Common.Cleanup;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Services;
using LightsOut.Api.Sessions;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Sessions.Repositories;

/// <summary>Deletes sessions that have ended, and login attempts that count no more.</summary>
public sealed class SessionCleanup(IDbContextFactory<AppDbContext> databases) : ICleanup
{
    public async Task DeleteOldAsync(DateTimeOffset now, CancellationToken cancel)
    {
        await using var database = await databases.CreateDbContextAsync(cancel);
        await SessionStore.DeleteEndedAsync(database, now, cancel);

        var firstAttempt = now - LoginLock.Period;
        await database.LoginAttempts
            .Where(one => (one.LockedUntil == null || one.LockedUntil <= now) && !one.Attempts.Any(at => at > firstAttempt))
            .ExecuteDeleteAsync(cancel);
    }
}
