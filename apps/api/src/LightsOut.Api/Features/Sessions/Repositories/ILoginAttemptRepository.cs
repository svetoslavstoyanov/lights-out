namespace LightsOut.Api.Features.Sessions.Repositories;

/// <summary>The recent attempts for one address, and until when it is locked.</summary>
public sealed record AttemptState(IReadOnlyList<DateTimeOffset> Attempts, DateTimeOffset? LockedUntil);

/// <summary>Each address is known only by its hash.</summary>
public interface ILoginAttemptRepository
{
    /// <summary>Locks the row of an address until the transaction ends. If there is none, it adds one.</summary>
    Task<AttemptState> LockAsync(byte[] emailHash);

    /// <summary>
    /// Sets the attempts of a row from <see cref="LockAsync"/>, and ends its lock. It is saved with the commit.
    /// </summary>
    Task SetAttemptsAsync(byte[] emailHash, IEnumerable<DateTimeOffset> attempts);

    /// <summary>
    /// Locks the address and empties its attempts if there are at least this many. Returns whether it did,
    /// so of several calls at the same moment, only one gets true.
    /// </summary>
    Task<bool> TryLockAddressAsync(byte[] emailHash, int attempts, DateTimeOffset until);

    Task DeleteAsync(byte[] emailHash);
}
