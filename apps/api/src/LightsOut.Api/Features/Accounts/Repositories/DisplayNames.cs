using LightsOut.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Repositories;

/// <summary>
/// Keeps display names unique, ignoring upper and lower case. Names are in two tables, those of accounts
/// and the reserved ones, so no index can do it: whoever takes a name locks it, asks whether it is taken
/// and saves it, all in one transaction.
/// </summary>
public sealed class DisplayNames(AppDbContext database, ILookupNormalizer normalizer)
{
    /// <summary>
    /// Waits for everyone else who takes this name, until the transaction ends. Each query after it sees
    /// what the others saved. It comes before every other lock, so that nobody waits in a circle.
    /// Returns the name in the form in which it is saved and compared.
    /// </summary>
    public async Task<string> LockAsync(string displayName)
    {
        var name = normalizer.NormalizeName(displayName)!;
        await database.LockTextAsync(TextLock.Name, name);
        return name;
    }

    /// <summary>
    /// Whether an account has the name, or it is reserved through an address. Both tables are read in
    /// one query, so that the time does not show which one has the name.
    /// </summary>
    /// <param name="name">What <see cref="LockAsync"/> returned.</param>
    /// <param name="holderId">
    /// The account whose own name does not count: the one that changes its name, or the unconfirmed one
    /// that a sign-up replaces.
    /// </param>
    /// <param name="addressId">The account of the caller's address: the name reserved through it does not count.</param>
    public Task<bool> IsTakenAsync(string name, Guid? holderId, Guid? addressId) =>
        database.Users
            .Where(one => one.NormalizedUserName == name && one.Id != holderId)
            .Select(one => one.Id)
            .Concat(database.ReservedNames
                .Where(one => one.NormalizedName == name && one.AccountId != addressId)
                .Select(one => one.AccountId))
            .AnyAsync();
}
