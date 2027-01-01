namespace LightsOut.Api.Features.Sessions.Repositories;

/// <summary>A session as it was read.</summary>
public sealed record SessionState(Guid AccountId, bool StayLoggedIn, DateTimeOffset LastActivityAt);

/// <summary>Each session is known only by the hash of its key.</summary>
public interface ISessionRepository
{
    /// <summary>Adds a session, which is saved with the commit.</summary>
    void Add(byte[] keyHash, Guid accountId, bool stayLoggedIn, DateTimeOffset now);

    Task<SessionState?> FindAsync(byte[] keyHash);

    /// <summary>The session if it belongs to this account, locked until the transaction ends.</summary>
    Task<SessionState?> LockAsync(byte[] keyHash, Guid accountId);

    /// <summary>
    /// Changes nothing if the latest activity is not before this time, such as when another request has
    /// written it, or if the session was deleted meanwhile.
    /// </summary>
    Task SetLastActivityAsync(byte[] keyHash, DateTimeOffset now, DateTimeOffset before);

    /// <summary>
    /// Deletes the session, if there is one, and returns its account. Of several calls at the same moment,
    /// only one gets it.
    /// </summary>
    Task<Guid?> DeleteAsync(byte[] keyHash);

    Task DeleteAllAsync(Guid accountId);
}
