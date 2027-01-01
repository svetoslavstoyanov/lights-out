using System.Net;
using LightsOut.Api.Features.Accounts.Requests;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>Changes the password of a logged-in player.</summary>
public interface IPasswordChangeService
{
    /// <summary>
    /// Ends all sessions of the account, and returns the new one for the browser with
    /// <paramref name="key"/>, or the reason why nothing has changed. It does not stop when the browser
    /// hangs up.
    /// </summary>
    Task<((string Key, bool StayLoggedIn)? Session, ProblemHttpResult? Refusal)> ChangeAsync(
        Guid accountId, ChangePasswordRequest request, string? key, IPAddress visitor);
}
