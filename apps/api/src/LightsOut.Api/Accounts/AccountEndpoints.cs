using System.Net.Mime;
using LightsOut.Api.Data;
using LightsOut.Api.Errors;
using LightsOut.Api.Security;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace LightsOut.Api.Accounts;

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

        app.MapPost("/confirmation-emails", RequestConfirmationEmail)
            .AllowAnonymous()
            .LimitEachConnection(limits => limits.EmailRequests)
            .WithName("requestConfirmationEmail")
            .WithSummary("Send a new confirmation link")
            .WithDescription("The answer is the same for every email address. Only an unconfirmed account gets an email.")
            .DescribeAnswers("202", "Accepted");

        app.MapPost("/email-link-checks", CheckEmailLinkAsync)
            .AllowAnonymous()
            .WithName("checkEmailLink")
            .WithSummary("Report whether a link still works, without using it")
            .WithDescription("A POST, so that the token is never part of an address.")
            .DescribeAnswers("200", "The state of the link");
    }

    /// <summary>Describes the successful answer, and the errors that every request with a body can get.</summary>
    private static void DescribeAnswers(this RouteHandlerBuilder endpoint, string status, string description) =>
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

    // It does not look for an account, so its answer and time are the same for every address.
    private static Accepted RequestConfirmationEmail(
        EmailRequest request, AccountEmails emails, ILookupNormalizer normalizer, HttpContext http)
    {
        emails.AddConfirmation(normalizer.NormalizeEmail(request.Email!), http.Connection.RemoteIpAddress!);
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
}
