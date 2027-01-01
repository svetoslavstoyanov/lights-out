using System.Net.Mime;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Accounts.Services;
using LightsOut.Api.Features.Sessions.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.OpenApi;

namespace LightsOut.Api.Features.Accounts;

public static class AccountEndpoints
{
    public static void MapAccounts(this IEndpointRouteBuilder app)
    {
        app.MapPost("/display-name-changes", ChangeDisplayNameAsync)
            .LimitEachAccount(limits => limits.NameChanges)
            .WithName("changeDisplayName")
            .WithSummary("Change the display name of the logged-in player")
            .WithDescription("Every request counts towards the limit of the account, also one that is refused.")
            .DescribeAnswers("204", "Changed")
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                operation.Responses!["500"].Description = "Unexpected failure. Nothing has changed.";
                return Task.CompletedTask;
            });

        app.MapPost("/password-changes", ChangePasswordAsync)
            .LimitEachConnection(limits => limits.Logins)
            .WithName("changePassword")
            .WithSummary("Set a new password and end all other sessions")
            .DescribeAnswers("204", "Changed. The session goes on with a new key, and the old one stops working.")
            .DescribePasswordCheck("The session cookie, described in web.md of 002-accounts");

        app.MapPost("/account-deletions", DeleteAccountAsync)
            .LimitEachConnection(limits => limits.Logins)
            .WithName("deleteAccount")
            .WithSummary("Delete the account of the logged-in player for good")
            .WithDescription("A POST, because the content of a DELETE has no meaning in HTTP.")
            .DescribeAnswers("204", "Deleted. All sessions have ended.")
            .DescribePasswordCheck("Removes the session cookie");
    }

    /// <summary>Describes the successful answer, and the errors that every request with a body can get.</summary>
    private static RouteHandlerBuilder DescribeAnswers(this RouteHandlerBuilder endpoint, string status, string description) =>
        endpoint
            .WithTags("Accounts")
            .Produces<ApiError>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
            .Produces<ApiError>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                operation.Responses![status].Description = description;
                operation.Responses["400"].Description = "validation_failed or bad_request";
                operation.Responses["500"].Description = "Unexpected failure";
                return Task.CompletedTask;
            });

    /// <summary>Describes an action that asks for the current password and then changes the session cookie.</summary>
    private static RouteHandlerBuilder DescribePasswordCheck(this RouteHandlerBuilder endpoint, string cookie) =>
        endpoint.AddOpenApiOperationTransformer((operation, _, _) =>
        {
            ((OpenApiResponse)operation.Responses!["204"]).Headers = new Dictionary<string, IOpenApiHeader>
            {
                ["Set-Cookie"] = new OpenApiHeader
                {
                    Description = cookie,
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                },
            };
            operation.Responses["400"].Description = "validation_failed, bad_request or wrong_password";
            operation.Responses["429"].Description = "login_locked or too_many_requests";
            operation.Responses["500"].Description = "Unexpected failure. Nothing has changed.";
            return Task.CompletedTask;
        });

    private static async Task<Results<NoContent, ProblemHttpResult>> ChangeDisplayNameAsync(
        ChangeDisplayNameRequest request, DisplayNameChanges changes, HttpContext http)
    {
        // The session has set Cache-Control already.
        return await changes.ChangeAsync(
            SignedInPlayer.AccountOf(http.User), request.DisplayName!, http.Connection.RemoteIpAddress!) is { } refusal
            ? refusal
            : TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ChangePasswordAsync(
        ChangePasswordRequest request, PasswordChanges changes, SessionCookie cookie, HttpContext http)
    {
        var (session, refusal) = await changes.ChangeAsync(
            SignedInPlayer.AccountOf(http.User), request, cookie.Read(http.Request), http.Connection.RemoteIpAddress!);
        if (refusal is not null)
        {
            return refusal;
        }

        // The session has set Cache-Control already.
        cookie.Write(http.Response, session!.Value.Key, session.Value.StayLoggedIn);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAccountAsync(
        DeleteAccountRequest request, AccountDeletions deletions, SessionCookie cookie, HttpContext http)
    {
        if (await deletions.DeleteAsync(
            SignedInPlayer.AccountOf(http.User), request.Password!, http.Connection.RemoteIpAddress!) is { } refusal)
        {
            return refusal;
        }

        // The session has set Cache-Control already.
        cookie.Remove(http.Response);
        return TypedResults.NoContent();
    }
}
