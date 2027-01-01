namespace LightsOut.Api.Features.Accounts.Repositories;

/// <summary>
/// Keeps display names unique, ignoring upper and lower case. Names are in two tables, those of accounts
/// and the reserved ones, so no index can do it: whoever takes a name locks it, asks whether it is taken
/// and saves it, all in one transaction.
/// </summary>
public interface IDisplayNameRepository
{
    /// <summary>
    /// Waits for everyone else who takes this name, until the transaction ends. Each query after it sees
    /// what the others saved. It comes before every other lock, so that nobody waits in a circle.
    /// Returns the name in the form in which it is saved and compared.
    /// </summary>
    Task<string> LockAsync(string displayName);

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
    Task<bool> IsTakenAsync(string name, Guid? holderId, Guid? addressId);

    /// <summary>Reserves the name through the address of this account, instead of an older one.</summary>
    Task ReserveAsync(Guid accountId, string name, DateTimeOffset now);

    /// <summary>Ends the reservation of this name through the address of this account, if there is one.</summary>
    Task ReleaseAsync(Guid accountId, string name);
}
