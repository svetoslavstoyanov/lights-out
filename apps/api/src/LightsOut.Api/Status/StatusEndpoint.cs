using LightsOut.Api.Settings;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Status;

public static class StatusEndpoint
{
    public static void MapStatus(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/v1/status", GetStatusAsync);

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
