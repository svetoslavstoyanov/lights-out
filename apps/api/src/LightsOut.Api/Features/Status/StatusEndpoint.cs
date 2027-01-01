using System.Net.Mime;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Settings;
using LightsOut.Api.Features.Status.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace LightsOut.Api.Features.Status;

public static class StatusEndpoint
{
    public static void MapStatus(this IEndpointRouteBuilder app) =>
        app.MapGet("/status", GetStatusAsync)
            .AllowAnonymous()
            .WithName("getStatus")
            .WithSummary("Report whether the API and database work")
            .WithTags("Status")
            .Produces<ApiError>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                var ok = (OpenApiResponse)operation.Responses!["200"];
                ok.Description = "The API works. The database may still be unavailable.";
                ok.Headers = new Dictionary<string, IOpenApiHeader>
                {
                    ["Cache-Control"] = new OpenApiHeader
                    {
                        Description = "Always no-store",
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                    },
                };
                operation.Responses["500"].Description = "Unexpected failure";
                return Task.CompletedTask;
            });

    private static async Task<Ok<StatusReport>> GetStatusAsync(
        DatabaseCheck databaseCheck,
        IOptions<ApiSettings> settings,
        TimeProvider time,
        HttpResponse response)
    {
        var database = await databaseCheck.RunAsync();
        response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new StatusReport(
            ComponentState.Ok,
            database,
            settings.Value.AppVersion,
            time.GetUtcNow()));
    }
}
