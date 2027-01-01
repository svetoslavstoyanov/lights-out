using LightsOut.Api.Common.Cleanup;
using LightsOut.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Common.Security;

/// <summary>Deletes security records.</summary>
public sealed class SecurityRecordCleanup(IDbContextFactory<AppDbContext> databases) : ICleanup
{
    public async Task DeleteOldAsync(DateTimeOffset now, CancellationToken cancel)
    {
        var firstRecord = now - TimeSpan.FromDays(90);
        await using var database = await databases.CreateDbContextAsync(cancel);

        // Leaves records that someone changes right now for the next run, as with the links. The deletion
        // of an account changes several.
        await database.Database.ExecuteSqlAsync($"""
            DELETE FROM "SecurityRecords" WHERE "Id" IN
                (SELECT "Id" FROM "SecurityRecords" WHERE "At" <= {firstRecord} FOR UPDATE SKIP LOCKED)
            """, cancel);
    }
}
