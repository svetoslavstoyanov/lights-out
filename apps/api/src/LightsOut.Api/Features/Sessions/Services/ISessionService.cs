namespace LightsOut.Api.Features.Sessions.Services;

/// <summary>Starts, finds and ends one session.</summary>
public interface ISessionService
{
    /// <summary>Adds a session, which is saved with the commit. The result is its key, which nothing else keeps.</summary>
    string Add(Guid accountId, bool stayLoggedIn);

    /// <summary>
    /// The account of the session with this key, or null if there is none that is still valid. Counts
    /// as activity.
    /// </summary>
    Task<Guid?> FindAccountAsync(string? key);

    /// <summary>
    /// Whether the session with this key is still valid. Only reads, so it is no activity and does not
    /// keep the session alive.
    /// </summary>
    Task<bool> IsValidAsync(string? key);

    /// <summary>
    /// Ends the session with this key, if there is one, and returns its account. Of several calls at
    /// the same moment, only one gets it. Whoever needs the row of an account too locks that one first,
    /// so that nobody waits in a circle.
    /// </summary>
    Task<Guid?> EndAsync(string? key);
}
