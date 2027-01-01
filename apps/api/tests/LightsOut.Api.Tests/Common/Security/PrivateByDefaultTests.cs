using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Common.Security;

/// <summary>
/// Every action has a requirement, also a public one. An endpoint that is no action has none, so it would
/// be public without being marked. Which actions are public is in the acceptance tests.
/// </summary>
public sealed class PrivateByDefaultTests : IAsyncDisposable
{
    private readonly TestApi _api = new();

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private static string?[] WithoutARequirement(WebApplicationFactory<Program> app) =>
        [.. app.Services.GetRequiredService<EndpointDataSource>().Endpoints.Cast<RouteEndpoint>()
            .Where(one => one.Metadata.GetMetadata<IAuthorizeData>() is null)
            .Select(one => one.RoutePattern.RawText)];

    [Fact]
    public void EveryEndpointHasARequirement() => Assert.Empty(WithoutARequirement(_api));

    // The description would still list a 401 for its actions.
    [Fact]
    public void NoWholeControllerIsPublic() =>
        Assert.DoesNotContain(typeof(Program).Assembly.GetTypes(), type => type.IsDefined(typeof(AllowAnonymousAttribute), inherit: true));

    // So that the first test cannot pass only because it finds nothing.
    [Fact]
    public async Task AnEndpointWithoutARequirementIsFound()
    {
        await using var app = _api.WithEndpoints(endpoints => endpoints.MapGet("/api/v1/outside", () => Results.NoContent()));

        Assert.Equal(["/api/v1/outside"], WithoutARequirement(app));
    }
}
