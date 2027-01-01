using System.Net;
using System.Net.Mime;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.OpenApi;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Accounts.Services;
using LightsOut.Api.Features.Sessions.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace LightsOut.Api.Features.Accounts;

/// <summary>What logged-in players do with their own account. Their session has set Cache-Control already.</summary>
[ApiController]
[Route("api/v1")]
[Tags("Accounts")]
public sealed class CurrentAccountController(
    IAccountService accounts,
    IDisplayNameChangeService nameChanges,
    IPasswordChangeService passwordChanges,
    IAccountDeletionService deletions,
    SessionCookie cookie) : ControllerBase
{
    private const string NothingChanged = "Unexpected failure. Nothing has changed.";
    private const string WrongPassword = "validation_failed, bad_request or wrong_password";
    private const string Locked = "login_locked or too_many_requests";

    private Guid AccountId => SignedInPlayer.AccountOf(User);

    private IPAddress Visitor => HttpContext.Connection.RemoteIpAddress!;

    [HttpGet("account")]
    [EndpointName("getAccount")]
    [EndpointSummary("The account of the logged-in player")]
    [ProducesResponseType<AccountDetails>(
        StatusCodes.Status200OK, MediaTypeNames.Application.Json, Description = "The account")]
    public async Task<Results<Ok<AccountDetails>, ProblemHttpResult>> GetAsync() =>
        await accounts.FindAsync(AccountId) is { } account
            ? TypedResults.Ok(account)
            // It can be deleted after its session was found.
            : ApiErrors.Problem(StatusCodes.Status401Unauthorized, "not_logged_in");

    [HttpPost("display-name-changes")]
    [LimitEachAccount(AccountLimit.NameChanges)]
    [EndpointName("changeDisplayName")]
    [EndpointSummary("Change the display name of the logged-in player")]
    [EndpointDescription("Every request counts towards the limit of the account, also one that is refused.")]
    [ProducesResponseType(StatusCodes.Status204NoContent, Description = "Changed")]
    [ProducesResponseType<ApiError>(
        StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson, Description = NothingChanged)]
    public async Task<Results<NoContent, ProblemHttpResult>> ChangeDisplayNameAsync(ChangeDisplayNameRequest request) =>
        await nameChanges.ChangeAsync(AccountId, request.DisplayName!, Visitor) is { } refusal
            ? refusal
            : TypedResults.NoContent();

    [HttpPost("password-changes")]
    [LimitEachConnection(ConnectionLimit.Logins, Description = Locked)]
    [EndpointName("changePassword")]
    [EndpointSummary("Set a new password and end all other sessions")]
    [ProducesResponseType(
        StatusCodes.Status204NoContent,
        Description = "Changed. The session goes on with a new key, and the old one stops working.")]
    [ResponseHeader(
        StatusCodes.Status204NoContent, "Set-Cookie", "The session cookie, described in web.md of 002-accounts")]
    [ProducesResponseType<ApiError>(
        StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson, Description = WrongPassword)]
    [ProducesResponseType<ApiError>(
        StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson, Description = NothingChanged)]
    public async Task<Results<NoContent, ProblemHttpResult>> ChangePasswordAsync(ChangePasswordRequest request)
    {
        var (session, refusal) = await passwordChanges.ChangeAsync(AccountId, request, cookie.Read(Request), Visitor);
        if (refusal is not null)
        {
            return refusal;
        }

        cookie.Write(Response, session!.Value.Key, session.Value.StayLoggedIn);
        return TypedResults.NoContent();
    }

    [HttpPost("account-deletions")]
    [LimitEachConnection(ConnectionLimit.Logins, Description = Locked)]
    [EndpointName("deleteAccount")]
    [EndpointSummary("Delete the account of the logged-in player for good")]
    [EndpointDescription("A POST, because the content of a DELETE has no meaning in HTTP.")]
    [ProducesResponseType(StatusCodes.Status204NoContent, Description = "Deleted. All sessions have ended.")]
    [ResponseHeader(StatusCodes.Status204NoContent, "Set-Cookie", "Removes the session cookie")]
    [ProducesResponseType<ApiError>(
        StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson, Description = WrongPassword)]
    [ProducesResponseType<ApiError>(
        StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson, Description = NothingChanged)]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteAccountAsync(DeleteAccountRequest request)
    {
        if (await deletions.DeleteAsync(AccountId, request.Password!, Visitor) is { } refusal)
        {
            return refusal;
        }

        cookie.Remove(Response);
        return TypedResults.NoContent();
    }
}
