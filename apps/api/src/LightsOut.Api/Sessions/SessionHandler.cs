using System.Text.Encodings.Web;
using LightsOut.Api.Errors;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Sessions;

/// <summary>Finds out who sent a request, and answers one that needs a session and has none.</summary>
public sealed class SessionHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Name = "session";

    /// <summary>
    /// Runs for every request, also for public endpoints and unknown addresses. There are no sessions
    /// yet, so it accepts nobody.
    /// </summary>
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
        Task.FromResult(AuthenticateResult.NoResult());

    /// <summary>Without <c>WWW-Authenticate</c>, because a session begins at the login page of the web app.</summary>
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.CacheControl = "no-store";
        return ApiErrors.Problem(StatusCodes.Status401Unauthorized, "not_logged_in").ExecuteAsync(Context);
    }
}
