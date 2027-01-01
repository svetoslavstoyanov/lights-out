using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Repositories;

public sealed class DisplayNameRepository(AppDbContext database, ILookupNormalizer normalizer) : IDisplayNameRepository
{
    public async Task<string> LockAsync(string displayName)
    {
        var name = normalizer.NormalizeName(displayName)!;
        await database.LockTextAsync(TextLock.Name, name);
        return name;
    }

    public Task<bool> IsTakenAsync(string name, Guid? holderId, Guid? addressId) =>
        database.Users
            .Where(one => one.NormalizedUserName == name && one.Id != holderId)
            .Select(one => one.Id)
            .Concat(database.ReservedNames
                .Where(one => one.NormalizedName == name && one.AccountId != addressId)
                .Select(one => one.AccountId))
            .AnyAsync();

    public async Task ReserveAsync(Guid accountId, string name, DateTimeOffset now)
    {
        // Not an update, because the cleanup may delete the old row at the same moment.
        await database.ReservedNames.Where(one => one.AccountId == accountId).ExecuteDeleteAsync();
        database.ReservedNames.Add(new ReservedName { AccountId = accountId, NormalizedName = name, ReservedAt = now });
    }

    public Task ReleaseAsync(Guid accountId, string name) =>
        database.ReservedNames.Where(one => one.AccountId == accountId && one.NormalizedName == name).ExecuteDeleteAsync();
}
