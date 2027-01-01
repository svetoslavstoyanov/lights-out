namespace LightsOut.Api.Features.Sessions.Contracts;

/// <summary>The sessions of one account. The caller has locked the account, in the same transaction.</summary>
public interface IAccountSessions
{
    Task EndAllAsync(Guid accountId);

    /// <summary>
    /// Replaces all sessions of an account by a new one that goes on for the browser with this key, with
    /// the same choice to stay logged in. Returns null and changes nothing if its session has ended. The
    /// new session is saved when the caller commits.
    /// </summary>
    Task<(string Key, bool StayLoggedIn)?> ReplaceAllAsync(Guid accountId, string? key);
}
