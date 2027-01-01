using System.Net;
using System.Net.Mime;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Accounts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace LightsOut.Api.Features.Accounts;

/// <summary>What works without a session: the sign-up and the links in emails.</summary>
[ApiController]
[Route("api/v1")]
[Tags("Accounts")]
public sealed class AccountsController(
    ISignUpService signUps,
    IEmailLinkService links,
    IEmailConfirmationService confirmations,
    IPasswordResetService resets,
    IAccountEmails emails,
    ILookupNormalizer normalizer) : ControllerBase
{
    private IPAddress Visitor => HttpContext.Connection.RemoteIpAddress!;

    [HttpPost("accounts")]
    [AllowAnonymous]
    [LimitEachConnection(ConnectionLimit.SignUps)]
    [EndpointName("signUp")]
    [EndpointSummary("Create an unconfirmed account and send an email")]
    [EndpointDescription("The answer is the same whether or not the email address has an account.")]
    [ProducesResponseType(StatusCodes.Status202Accepted, Description = "Accepted. An email follows.")]
    public async Task<Results<Accepted, ProblemHttpResult>> SignUpAsync(SignUpRequest request)
    {
        if (!await signUps.TryAddAsync(request, Visitor))
        {
            return ApiErrors.InvalidFields((nameof(SignUpRequest.DisplayName), "taken"));
        }

        return Accept();
    }

    // It does not look for an account, so its answer and time are the same for every address.
    [HttpPost("confirmation-emails")]
    [AllowAnonymous]
    [LimitEachConnection(ConnectionLimit.EmailRequests)]
    [EndpointName("requestConfirmationEmail")]
    [EndpointSummary("Send a new confirmation link")]
    [EndpointDescription("The answer is the same for every email address. Only an unconfirmed account gets an email.")]
    [ProducesResponseType(StatusCodes.Status202Accepted, Description = "Accepted")]
    public Accepted RequestConfirmationEmail(EmailRequest request)
    {
        emails.AddConfirmation(normalizer.NormalizeEmail(request.Email!), Visitor);
        return Accept();
    }

    // As above, it only adds a job.
    [HttpPost("password-reset-emails")]
    [AllowAnonymous]
    [LimitEachConnection(ConnectionLimit.EmailRequests)]
    [EndpointName("requestPasswordResetEmail")]
    [EndpointSummary("Send a link to set a new password")]
    [EndpointDescription(
        "The answer is the same for every email address. A confirmed account gets the link. An "
        + "unconfirmed one gets an email that leads to the sign-up page.")]
    [ProducesResponseType(StatusCodes.Status202Accepted, Description = "Accepted")]
    public Accepted RequestPasswordResetEmail(EmailRequest request)
    {
        emails.AddPasswordReset(normalizer.NormalizeEmail(request.Email!), Visitor);
        return Accept();
    }

    [HttpPost("email-link-checks")]
    [AllowAnonymous]
    [EndpointName("checkEmailLink")]
    [EndpointSummary("Report whether a link still works, without using it")]
    [EndpointDescription("A POST, so that the token is never part of an address.")]
    [ProducesResponseType<EmailLinkCheck>(
        StatusCodes.Status200OK, MediaTypeNames.Application.Json, Description = "The state of the link")]
    public async Task<Ok<EmailLinkCheck>> CheckEmailLinkAsync(EmailLinkCheckRequest request)
    {
        var (_, state) = await links.FindAsync(request.Token!, request.Purpose);
        DoNotStore();
        return TypedResults.Ok(new EmailLinkCheck(state));
    }

    [HttpPost("email-confirmations")]
    [AllowAnonymous]
    [LimitEachConnection(ConnectionLimit.Logins, Description = "login_locked or too_many_requests")]
    [EndpointName("confirmEmail")]
    [EndpointSummary("Confirm an email address with a link and the password")]
    [ProducesResponseType(StatusCodes.Status204NoContent, Description = "Confirmed")]
    [ProducesResponseType<ApiError>(
        StatusCodes.Status400BadRequest,
        MediaTypeNames.Application.ProblemJson,
        Description = "validation_failed, wrong_password, or one of the link codes")]
    public async Task<Results<NoContent, ProblemHttpResult>> ConfirmEmailAsync(ConfirmEmailRequest request)
    {
        if (await confirmations.ConfirmAsync(request, Visitor) is { } refusal)
        {
            return refusal;
        }

        DoNotStore();
        return TypedResults.NoContent();
    }

    // Without a limit, because a token cannot be guessed and a wrong one costs only one query.
    [HttpPost("password-resets")]
    [AllowAnonymous]
    [EndpointName("resetPassword")]
    [EndpointSummary("Set a new password with a link and end all sessions")]
    [ProducesResponseType(StatusCodes.Status204NoContent, Description = "The new password is set")]
    [ProducesResponseType<ApiError>(
        StatusCodes.Status400BadRequest,
        MediaTypeNames.Application.ProblemJson,
        Description = "validation_failed or one of the link codes")]
    public async Task<Results<NoContent, ProblemHttpResult>> ResetPasswordAsync(ResetPasswordRequest request)
    {
        if (await resets.ResetAsync(request, Visitor) is { } refusal)
        {
            return refusal;
        }

        DoNotStore();
        return TypedResults.NoContent();
    }

    private Accepted Accept()
    {
        DoNotStore();
        return TypedResults.Accepted((string?)null);
    }

    private void DoNotStore() => Response.Headers.CacheControl = "no-store";
}
