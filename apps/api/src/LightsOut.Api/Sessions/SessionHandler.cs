using System.Security.Claims;
using System.Text.Encodings.Web;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Sessions;

/// <summary>Finds out who sent a request, and answers one that needs a session and has none.</summary>
public sealed class SessionHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IDbContextFactory<AppDbContext> databases,
    SessionStore sessions,
    SessionCookie cookie)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Name = "session";

    /// <summary>
    /// Runs for every request, but looks for a session only when the endpoint needs one. Public
    /// endpoints are no activity, and they work without the database.
    /// </summary>
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Context.GetEndpoint() is not { } endpoint || !SessionServices.NeedsSession(endpoint.Metadata))
        {
            return AuthenticateResult.NoResult();
        }

        await using var database = await databases.CreateDbContextAsync();
        if (await sessions.FindAccountAsync(database, cookie.Read(Request)) is not { } accountId)
        {
            return AuthenticateResult.NoResult();
        }

        Response.Headers.CacheControl = "no-store";
        var player = new ClaimsIdentity([new(ClaimTypes.NameIdentifier, accountId.ToString())], Name);
        return AuthenticateResult.Success(new(new ClaimsPrincipal(player), Name));
    }

    /// <summary>The account of the player who sent a private request.</summary>
    public static Guid AccountOf(ClaimsPrincipal player) => Guid.Parse(player.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>Without <c>WWW-Authenticate</c>, because a session begins at the login page of the web app.</summary>
    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        ApiErrors.Problem(StatusCodes.Status401Unauthorized, "not_logged_in").ExecuteAsync(Context);
}
