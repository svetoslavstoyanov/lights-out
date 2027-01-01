using System.Net.Mime;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Contracts;
using LightsOut.Api.Features.Sessions.Requests;
using LightsOut.Api.Features.Sessions.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

namespace LightsOut.Api.Features.Sessions;

public static class SessionEndpoints
{
    public static void MapSessions(this IEndpointRouteBuilder app)
    {
        app.MapPost("/sessions", LogInAsync)
            .AllowAnonymous()
            .LimitEachConnection(limits => limits.Logins)
            .WithName("logIn")
            .WithSummary("Start a session")
            .WithTags("Sessions")
            .Produces<ApiError>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
            .Produces<ApiError>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
            .Produces<ApiError>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                var loggedIn = (OpenApiResponse)operation.Responses!["204"];
                loggedIn.Description = "Logged in";
                loggedIn.Headers = new Dictionary<string, IOpenApiHeader>
                {
                    ["Set-Cookie"] = new OpenApiHeader
                    {
                        Description = "The session cookie, described in web.md",
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                    },
                };
                operation.Responses["400"].Description = "validation_failed or bad_request";
                operation.Responses["401"].Description =
                    "invalid_credentials, the same for a wrong password, an unknown address and one that is not confirmed yet";
                operation.Responses["429"].Description = "login_locked or too_many_requests";
                operation.Responses["500"].Description = "Unexpected failure";
                return Task.CompletedTask;
            });

        app.MapDelete("/sessions/current", LogOutAsync)
            .WithName("logOut")
            .WithSummary("End this session and remove its cookie")
            .WithTags("Sessions")
            .Produces<ApiError>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                operation.Responses!["204"].Description = "Logged out";
                operation.Responses["500"].Description = "Unexpected failure";
                return Task.CompletedTask;
            });
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> LogInAsync(
        LogInRequest request, LogIns logIns, SessionCookie cookie, HttpContext http)
    {
        var (key, refusal) = await logIns.LogInAsync(request, cookie.Read(http.Request), http.Connection.RemoteIpAddress!);
        if (refusal is not null)
        {
            return refusal;
        }

        cookie.Write(http.Response, key!, request.StayLoggedIn!.Value);
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> LogOutAsync(
        AppDbContext database, SecurityRecorder recorder, SessionCookie cookie, HttpContext http)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        // The record needs the account, and a deletion locks the account before its sessions. In another
        // order, the two would wait for each other. If the account is gone, so is the session.
        await database.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM "Accounts" WHERE "Id" = {SignedInPlayer.AccountOf(http.User)} FOR KEY SHARE""");
        // Null if another request has ended the session since this one found it, such as after two
        // clicks. That one has the record, and this player is logged out too.
        if (await SessionStore.EndAsync(database, cookie.Read(http.Request)) is { } accountId)
        {
            recorder.Add(database, SecurityRecordType.LoggedOut, http.Connection.RemoteIpAddress!, accountId);
            await database.SaveChangesAsync();
        }

        await transaction.CommitAsync();
        cookie.Remove(http.Response);
        return TypedResults.NoContent();
    }
}
