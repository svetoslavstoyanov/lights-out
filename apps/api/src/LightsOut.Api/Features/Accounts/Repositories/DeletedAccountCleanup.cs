using LightsOut.Api.Common.Cleanup;
using LightsOut.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Repositories;

/// <summary>Deletes from the list of deleted accounts.</summary>
public sealed class DeletedAccountCleanup(IDbContextFactory<AppDbContext> databases) : ICleanup
{
    public async Task DeleteOldAsync(DateTimeOffset now, CancellationToken cancel)
    {
        var lastMonth = now - TimeSpan.FromDays(30);
        await using var database = await databases.CreateDbContextAsync(cancel);
        await database.DeletedAccounts.Where(one => one.DeletedAt <= lastMonth).ExecuteDeleteAsync(cancel);
    }
}
