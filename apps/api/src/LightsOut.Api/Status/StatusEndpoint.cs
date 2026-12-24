using LightsOut.Api.Settings;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace LightsOut.Api.Status;

public static class StatusEndpoint
{
    public static void MapStatus(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/v1/status", GetStatusAsync)
            .WithName("getStatus")
            .WithSummary("Report whether the API and database work")
            .WithTags("Status")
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
                return Task.CompletedTask;
            });

    private static async Task<Ok<StatusReport>> GetStatusAsync(
        DatabaseCheck databaseCheck,
        IOptions<ApiSettings> settings,
        HttpResponse response)
    {
        var database = await databaseCheck.RunAsync();
        response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new StatusReport(
            ComponentState.Ok,
            database,
            settings.Value.AppVersion,
            DateTimeOffset.UtcNow));
    }
}
