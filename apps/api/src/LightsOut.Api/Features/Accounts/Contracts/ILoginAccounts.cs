namespace LightsOut.Api.Features.Accounts.Contracts;

/// <summary>What a login needs to know about an account.</summary>
public sealed record LoginAccount(Guid Id, string PasswordHash, bool EmailConfirmed);

/// <summary>
/// The accounts for logins and logouts. Every address is a normalised one, and everything happens in the
/// transaction of the caller, if there is one. Whoever locks login attempts or sessions too locks the
/// account first, so that nobody waits in a circle.
/// </summary>
public interface ILoginAccounts
{
    /// <summary>The account with this address as it is now, without a lock, or null.</summary>
    Task<LoginAccount?> FindAsync(string email);

    /// <summary>
    /// The account as it is now, or null. Until the transaction ends, everyone else who locks or changes it
    /// waits. Others can still save rows that name it, such as a security record.
    /// </summary>
    Task<LoginAccount?> LockAsync(string email);

    /// <summary>
    /// Keeps the account from being deleted until the transaction ends, and waits for a deletion that is
    /// on its way. Nothing happens if it is gone.
    /// </summary>
    Task KeepAsync(Guid accountId);

    Task SetPasswordHashAsync(Guid accountId, string passwordHash);
}
