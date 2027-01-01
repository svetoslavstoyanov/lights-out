using LightsOut.Api.Common.Cleanup;
using LightsOut.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Repositories;

/// <summary>Deletes unconfirmed accounts, reserved names and email links.</summary>
public sealed class AccountCleanup(IDbContextFactory<AppDbContext> databases) : ICleanup
{
    public async Task DeleteOldAsync(DateTimeOffset now, CancellationToken cancel)
    {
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
    }
}
