using System.Net.Mime;
using LightsOut.Api.Errors;
using LightsOut.Api.Security;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Accounts;

public static class AccountEndpoints
{
    public static void MapAccounts(this IEndpointRouteBuilder app) =>
        app.MapPost("/accounts", SignUpAsync)
            .AllowAnonymous()
            .LimitEachConnection(limits => limits.SignUps)
            .WithName("signUp")
            .WithSummary("Create an unconfirmed account and send an email")
            .WithDescription("The answer is the same whether or not the email address has an account.")
            .WithTags("Accounts")
            .Produces<ApiError>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
            .Produces<ApiError>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                operation.Responses!["202"].Description = "Accepted. An email follows.";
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
}
