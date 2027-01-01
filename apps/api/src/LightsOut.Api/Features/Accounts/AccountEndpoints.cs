using System.Net.Mime;
using System.Security.Claims;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Accounts.Services;
using LightsOut.Api.Features.Sessions.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

namespace LightsOut.Api.Features.Accounts;

public static class AccountEndpoints
{
    public static void MapAccounts(this IEndpointRouteBuilder app)
    {
        app.MapPost("/accounts", SignUpAsync)
            .AllowAnonymous()
            .LimitEachConnection(limits => limits.SignUps)
            .WithName("signUp")
            .WithSummary("Create an unconfirmed account and send an email")
            .WithDescription("The answer is the same whether or not the email address has an account.")
            .DescribeAnswers("202", "Accepted. An email follows.");

        app.MapGet("/account", GetAccountAsync)
            .WithName("getAccount")
            .WithSummary("The account of the logged-in player")
            .WithTags("Accounts")
            .Produces<ApiError>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                operation.Responses!["200"].Description = "The account";
                operation.Responses["500"].Description = "Unexpected failure";
                return Task.CompletedTask;
            });

        app.MapPost("/confirmation-emails", RequestConfirmationEmail)
            .AllowAnonymous()
            .LimitEachConnection(limits => limits.EmailRequests)
            .WithName("requestConfirmationEmail")
            .WithSummary("Send a new confirmation link")
            .WithDescription("The answer is the same for every email address. Only an unconfirmed account gets an email.")
            .DescribeAnswers("202", "Accepted");

        app.MapPost("/password-reset-emails", RequestPasswordResetEmail)
            .AllowAnonymous()
            .LimitEachConnection(limits => limits.EmailRequests)
            .WithName("requestPasswordResetEmail")
            .WithSummary("Send a link to set a new password")
            .WithDescription(
                "The answer is the same for every email address. A confirmed account gets the link. An "
                + "unconfirmed one gets an email that leads to the sign-up page.")
            .DescribeAnswers("202", "Accepted");

        app.MapPost("/email-link-checks", CheckEmailLinkAsync)
            .AllowAnonymous()
            .WithName("checkEmailLink")
            .WithSummary("Report whether a link still works, without using it")
            .WithDescription("A POST, so that the token is never part of an address.")
            .DescribeAnswers("200", "The state of the link");

        app.MapPost("/email-confirmations", ConfirmEmailAsync)
            .AllowAnonymous()
            .LimitEachConnection(limits => limits.Logins)
            .WithName("confirmEmail")
            .WithSummary("Confirm an email address with a link and the password")
            .DescribeAnswers("204", "Confirmed")
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                operation.Responses!["400"].Description = "validation_failed, wrong_password, or one of the link codes";
                operation.Responses["429"].Description = "login_locked or too_many_requests";
                return Task.CompletedTask;
            });

        // Without a limit, because a token cannot be guessed and a wrong one costs only one query.
        app.MapPost("/password-resets", ResetPasswordAsync)
            .AllowAnonymous()
            .WithName("resetPassword")
            .WithSummary("Set a new password with a link and end all sessions")
            .DescribeAnswers("204", "The new password is set")
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                operation.Responses!["400"].Description = "validation_failed or one of the link codes";
                return Task.CompletedTask;
            });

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

    private static async Task<Results<Accepted, ProblemHttpResult>> SignUpAsync(
        SignUpRequest request, SignUps signUps, HttpContext http)
    {
        if (!await signUps.TryAddAsync(request, http.Connection.RemoteIpAddress!))
        {
            return ApiErrors.InvalidFields((nameof(SignUpRequest.DisplayName), "taken"));
        }

        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Accepted((string?)null);
    }

    private static async Task<Results<Ok<AccountDetails>, ProblemHttpResult>> GetAccountAsync(
        ClaimsPrincipal player, AppDbContext database)
    {
        var id = SignedInPlayer.AccountOf(player);
        var account = await database.Users.Where(one => one.Id == id)
            .Select(one => new AccountDetails(one.UserName!, one.Email!))
            .SingleOrDefaultAsync();
        // It can be deleted after its session was found.
        return account is null
            ? ApiErrors.Problem(StatusCodes.Status401Unauthorized, "not_logged_in")
            : TypedResults.Ok(account);
    }

    // It does not look for an account, so its answer and time are the same for every address.
    private static Accepted RequestConfirmationEmail(
        EmailRequest request, AccountEmails emails, ILookupNormalizer normalizer, HttpContext http)
    {
        emails.AddConfirmation(normalizer.NormalizeEmail(request.Email!), http.Connection.RemoteIpAddress!);
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Accepted((string?)null);
    }

    // As above, it only adds a job.
    private static Accepted RequestPasswordResetEmail(
        EmailRequest request, AccountEmails emails, ILookupNormalizer normalizer, HttpContext http)
    {
        emails.AddPasswordReset(normalizer.NormalizeEmail(request.Email!), http.Connection.RemoteIpAddress!);
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Accepted((string?)null);
    }

    private static async Task<Ok<EmailLinkCheck>> CheckEmailLinkAsync(
        EmailLinkCheckRequest request, AppDbContext database, EmailLinks links, HttpResponse response)
    {
        var link = await EmailLinks.FindAsync(database, request.Token!, request.Purpose);
        response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new EmailLinkCheck(links.StateOf(link)));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ConfirmEmailAsync(
        ConfirmEmailRequest request, EmailConfirmations confirmations, HttpContext http)
    {
        if (await confirmations.ConfirmAsync(request, http.Connection.RemoteIpAddress!) is { } error)
        {
            return error;
        }

        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ResetPasswordAsync(
        ResetPasswordRequest request, PasswordResets resets, HttpContext http)
    {
        if (await resets.ResetAsync(request, http.Connection.RemoteIpAddress!) is { } error)
        {
            return error;
        }

        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.NoContent();
    }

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
