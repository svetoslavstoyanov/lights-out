using LightsOut.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Status.Repositories;

/// <summary>With a context of its own, because the query may still run after the request has ended.</summary>
public sealed class StatusRepository(IDbContextFactory<AppDbContext> databases) : IStatusRepository
{
    public async Task QueryAsync(CancellationToken cancel)
    {
        await using var database = await databases.CreateDbContextAsync(cancel);
        await database.Database.ExecuteSqlRawAsync("SELECT 1", cancel);
    }
}
