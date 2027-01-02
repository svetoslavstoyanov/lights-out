using System.Net.Mime;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.OpenApi;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Sessions.Contracts;
using LightsOut.Api.Features.Sessions.Requests;
using LightsOut.Api.Features.Sessions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace LightsOut.Api.Features.Sessions;

[ApiController]
[Route("api/v1/sessions")]
[Tags("Sessions")]
public sealed class SessionsController(ILoginService logins, ISessionService sessions, SessionCookie cookie)
    : ControllerBase
{
    [HttpPost]
    [AllowAnonymous]
    [LimitEachConnection(ConnectionLimit.Logins, Description = "login_locked or too_many_requests")]
    [EndpointName("logIn")]
    [EndpointSummary("Start a session")]
    [ProducesResponseType(StatusCodes.Status204NoContent, Description = "Logged in")]
    [ResponseHeader(StatusCodes.Status204NoContent, "Set-Cookie", "The session cookie, described in web.md")]
    [ProducesResponseType<ApiError>(
        StatusCodes.Status401Unauthorized,
        MediaTypeNames.Application.ProblemJson,
        Description = "invalid_credentials, the same for a wrong password, an unknown address and one that is not confirmed yet")]
    public async Task<Results<NoContent, ProblemHttpResult>> LogInAsync(LogInRequest request)
    {
        var (key, refusal) = await logins.LogInAsync(request, cookie.Read(Request), HttpContext.Connection.RemoteIpAddress!);
        if (refusal is not null)
        {
            return refusal;
        }

        cookie.Write(Response, key!, request.StayLoggedIn!.Value);
        Response.Headers.CacheControl = "no-store";
        return TypedResults.NoContent();
    }

    // Public, so that SessionHandler does not look for the session, which would count as activity.
    [HttpGet("current")]
    [AllowAnonymous]
    [EndpointName("getSession")]
    [EndpointSummary("Report whether the visitor is logged in")]
    [EndpointDescription("It does not count as activity, so it never keeps a session alive.")]
    [ProducesResponseType<SessionCheck>(
        StatusCodes.Status200OK,
        MediaTypeNames.Application.Json,
        Description = "Whether the session cookie belongs to a session that is still valid")]
    [ResponseHeader(StatusCodes.Status200OK, "Cache-Control", "Always no-store")]
    public async Task<Ok<SessionCheck>> GetAsync()
    {
        var loggedIn = await sessions.IsValidAsync(cookie.Read(Request));
        Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new SessionCheck(loggedIn));
    }

    [HttpDelete("current")]
    [EndpointName("logOut")]
    [EndpointSummary("End this session and remove its cookie")]
    [ProducesResponseType(StatusCodes.Status204NoContent, Description = "Logged out")]
    public async Task<NoContent> LogOutAsync()
    {
        await logins.LogOutAsync(
            SignedInPlayer.AccountOf(User), cookie.Read(Request), HttpContext.Connection.RemoteIpAddress!);
        cookie.Remove(Response);
        return TypedResults.NoContent();
    }
}
