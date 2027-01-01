using LightsOut.Api.Features.Accounts.Services;

namespace LightsOut.Api.Features.Accounts.Repositories;

/// <summary>An account as it was read.</summary>
public sealed record AccountState(
    Guid Id,
    string DisplayName,
    string Email,
    string NormalizedEmail,
    bool EmailConfirmed,
    string PasswordHash,
    string Language);

/// <summary>What a sign-up saves.</summary>
public sealed record SignedUpAccount(
    Guid Id,
    string DisplayName,
    string NormalizedName,
    string Email,
    string NormalizedEmail,
    string PasswordHash,
    string Language,
    DateTimeOffset SignedUpAt,
    string TermsVersion,
    string PrivacyVersion);

/// <summary>Every address in a parameter is a normalised one. A lock ends with the transaction.</summary>
public interface IAccountRepository
{
    Task<AccountDetails?> FindDetailsAsync(Guid id);

    Task<string?> FindAddressAsync(Guid id);

    /// <summary>The account as it is now, without a lock.</summary>
    Task<AccountState?> FindAsync(Guid id, CancellationToken cancel = default);

    /// <inheritdoc cref="FindAsync(Guid, CancellationToken)"/>
    Task<AccountState?> FindAsync(string email, CancellationToken cancel = default);

    /// <summary>
    /// The account as it is now. Everyone else who locks or changes it waits. Others can still save rows
    /// that name it, such as a security record with a connection of its own.
    /// </summary>
    Task<AccountState?> LockAsync(string email, CancellationToken cancel = default);

    /// <summary>
    /// The account as it is now, for a change of its name or password or for its deletion. Unlike with
    /// <see cref="LockAsync"/>, whoever saves a row that names it waits too.
    /// </summary>
    Task<AccountState?> LockForChangeAsync(Guid id);

    /// <summary>
    /// Waits for every other sign-up with this address, and then locks its account like
    /// <see cref="LockForChangeAsync"/>, if there is one.
    /// </summary>
    Task<AccountState?> LockForSignUpAsync(string email);

    /// <summary>Waits for a deletion that is on its way, and keeps others from starting one.</summary>
    Task KeepAsync(Guid id);

    /// <summary>
    /// Creates the account, or replaces everything in the one with this ID, which is locked by
    /// <see cref="LockForSignUpAsync"/>. It saves at once, with what was added before.
    /// </summary>
    Task SaveSignUpAsync(SignedUpAccount account);

    Task ConfirmEmailAsync(Guid id);

    Task SetPasswordHashAsync(Guid id, string passwordHash);

    /// <param name="id">The account.</param>
    /// <param name="displayName">The name as the player wrote it.</param>
    /// <param name="name">What <see cref="IDisplayNameRepository.LockAsync"/> returned.</param>
    Task SetDisplayNameAsync(Guid id, string displayName, string name);

    /// <summary>
    /// Deletes the account with everything that belongs to it, and empties the account in its security
    /// records. The transaction saves with its commit that it was deleted, for a restored backup.
    /// </summary>
    Task DeleteAsync(Guid id, DateTimeOffset now);
}
