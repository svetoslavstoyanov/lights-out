using System.Net;
using LightsOut.Api.Features.Sessions.Requests;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Features.Sessions.Services;

/// <summary>
/// Starts sessions with an email address and a password, and ends them. A caller must not learn whether an
/// address has an account: every failed login has the same answer and, as far as possible, the same work.
/// </summary>
public interface ILoginService
{
    /// <summary>
    /// Returns the key of a new session, or the reason why there is none. <paramref name="oldKey"/> is
    /// the one that the browser had. Its session ends only if the login succeeds.
    /// </summary>
    Task<(string? Key, ProblemHttpResult? Refusal)> LogInAsync(LogInRequest request, string? oldKey, IPAddress visitor);

    /// <summary>Ends the session with this key of a logged-in player.</summary>
    Task LogOutAsync(Guid accountId, string? key, IPAddress visitor);
}
