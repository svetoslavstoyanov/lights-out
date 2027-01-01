using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Sessions;
using LightsOut.Api.Tests.Common.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace LightsOut.Api.Tests.Sessions;

/// <summary>Every endpoint needs a session, unless it is marked as public.</summary>
public sealed class PrivateByDefaultTests : IAsyncDisposable
{
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";

    /// <summary>A new public endpoint is added here on purpose, after a look at what it shows.</summary>
    private static readonly string[] PublicEndpoints =
    [
        "GET /api/v1/status",
        "POST /api/v1/accounts",
        "POST /api/v1/confirmation-emails",
        "POST /api/v1/email-confirmations",
        "POST /api/v1/email-link-checks",
        "POST /api/v1/password-reset-emails",
        "POST /api/v1/password-resets",
        "POST /api/v1/sessions",
    ];

    private readonly TestApi _api = new();
    private readonly WebApplicationFactory<Program> _app;
    private int _runs;

    public PrivateByDefaultTests() => _app = _api.WithEndpoints(
        endpoints =>
        {
            // The same group as in Program.cs.
            var group = endpoints.MapApiGroup();
            group.MapPost("/private", (Request request) => Interlocked.Increment(ref _runs))
                .LimitEachConnection(limits => limits.Logins);
            group.MapGet("/forbidden", () => Results.Forbid()).AllowAnonymous();
            endpoints.MapGet("/api/v1/outside", () => Results.NoContent());
        },
        settings: ("LIMIT_LOGINS", "1"));

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public sealed record Request([property: MinLength(3, ErrorMessage = "too_short")] string Name);

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
    }

    private static RouteEndpoint[] EndpointsOf(WebApplicationFactory<Program> app) =>
        [.. app.Services.GetRequiredService<EndpointDataSource>().Endpoints.Cast<RouteEndpoint>()];

    // The route of a controller has no slash at its start.
    private static string NameOf(RouteEndpoint endpoint) =>
        $"{string.Join(',', endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"])} /{endpoint.RoutePattern.RawText?.TrimStart('/')}";

    /// <summary>Only the group adds this requirement, to its public endpoints too.</summary>
    private static string[] OutsideTheGroup(WebApplicationFactory<Program> app) =>
        [.. EndpointsOf(app).Where(one => one.Metadata.GetMetadata<IAuthorizeData>() is null).Select(NameOf)];

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? body = null, string? key = null)
    {
        using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Add("traceparent", $"00-{TraceId}-00f067aa0ba902b7-01");
        request.Content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json");
        if (key is not null)
        {
            request.Headers.Add("Cookie", $"session={key}");
        }

        return await client.SendAsync(request, Cancel);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, int status, string code)
    {
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var error = JsonElement.Parse(await response.Content.ReadAsStringAsync(Cancel));
        Assert.Equal(["status", "code", "traceId"], error.EnumerateObject().Select(field => field.Name));
        Assert.Equal(status, error.GetProperty("status").GetInt32());
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.Equal(TraceId, error.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task OnlyTheExpectedEndpointsArePublicAndAllAreInTheGroup()
    {
        await using var api = new TestApi();

        Assert.Equal(
            PublicEndpoints.Order(StringComparer.Ordinal),
            EndpointsOf(api).Where(one => one.Metadata.GetMetadata<IAllowAnonymous>() is not null)
                .Select(NameOf).Order(StringComparer.Ordinal));
        Assert.Empty(OutsideTheGroup(api));
    }

    // So that the test above cannot pass only because it finds nothing.
    [Fact]
    public void AnEndpointOutsideTheGroupIsFound() =>
        Assert.Equal(["GET /api/v1/outside"], OutsideTheGroup(_app));

    [Theory]
    [InlineData("""{"name":"long enough"}""")]
    [InlineData("""{"name":"a"}""")]
    [InlineData("""{"name":""")]
    [InlineData("")]
    public async Task WithoutASessionAPrivateEndpointSaysOnlyThat(string body)
    {
        // More often than its limit allows, which is therefore not reached.
        for (var time = 0; time < 3; time++)
        {
            using var response = await SendAsync(HttpMethod.Post, "/api/v1/private", body);

            await AssertErrorAsync(response, 401, "not_logged_in");
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Empty(response.Headers.WwwAuthenticate);
            Assert.Null(response.Headers.Location);
        }

        Assert.Equal(0, _runs);
    }

    [Fact]
    public async Task ARefusedRequestHasItsLineInTheLog()
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/v1/private", "{}");

        Assert.Contains(_api.Logs.Lines, line => line.Contains(
            "[method, POST] [route, /api/v1/private] [status, 401]", StringComparison.Ordinal)
            && line.Contains($"[traceId, {TraceId}]", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUnknownAddressAndAWrongMethodNeedNoSession()
    {
        using var unknown = await SendAsync(HttpMethod.Get, "/api/v1/nothing");
        using var wrongMethod = await SendAsync(HttpMethod.Get, "/api/v1/private");

        await AssertErrorAsync(unknown, 404, "not_found");
        await AssertErrorAsync(wrongMethod, 405, "method_not_allowed");
        Assert.Equal(["POST"], wrongMethod.Content.Headers.Allow);
    }

    // No database answers here, so a lookup would fail.
    [Fact]
    public async Task OnlyAPrivateEndpointWithAPossibleKeyLooksForItsSession()
    {
        var possible = new string('A', 43);

        foreach (var key in new[] { "", "a", possible + "A", new string('A', 20_000) })
        {
            using var impossible = await SendAsync(HttpMethod.Post, "/api/v1/private", "{}", key);
            await AssertErrorAsync(impossible, 401, "not_logged_in");
        }

        using var open = await SendAsync(HttpMethod.Get, "/api/v1/forbidden", key: possible);
        await AssertErrorAsync(open, 403, "request_failed");
        using var unknown = await SendAsync(HttpMethod.Get, "/api/v1/nothing", key: possible);
        await AssertErrorAsync(unknown, 404, "not_found");
        using var wrongMethod = await SendAsync(HttpMethod.Get, "/api/v1/private", key: possible);
        await AssertErrorAsync(wrongMethod, 405, "method_not_allowed");

        using var hidden = await SendAsync(HttpMethod.Post, "/api/v1/private", "{}", possible);
        await AssertErrorAsync(hidden, 500, "internal_error");
        Assert.Equal(0, _runs);
        Assert.All(_api.Logs.Lines, line => Assert.DoesNotContain("AAAAAAAA", line, StringComparison.Ordinal));
    }

    // No code of its own until a feature has roles, such as the admin area.
    [Fact]
    public async Task AForbiddenRequestHasTheSharedFormat()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/v1/forbidden");

        await AssertErrorAsync(response, 403, "request_failed");
    }

    // As agreed in contracts/openapi.yaml.
    [Fact]
    public async Task OnlyAPrivateEndpointIsDescribedWithASessionAndItsRefusal()
    {
        var provider = _app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
        var text = await (await provider.GetOpenApiDocumentAsync(Cancel)).SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, Cancel);
        var document = JsonElement.Parse(text);
        var paths = document.GetProperty("paths");

        var hidden = paths.GetProperty("/api/v1/private").GetProperty("post");
        Assert.Equal("""[{"session":[]}]""", JsonSerializer.Serialize(hidden.GetProperty("security")));
        var refusal = hidden.GetProperty("responses").GetProperty("401");
        Assert.Equal("not_logged_in", refusal.GetProperty("description").GetString());
        Assert.Equal(
            "#/components/schemas/ApiError",
            refusal.GetProperty("content").GetProperty("application/problem+json").GetProperty("schema").GetProperty("$ref").GetString());

        var open = paths.GetProperty("/api/v1/status").GetProperty("get");
        Assert.False(open.TryGetProperty("security", out _));
        Assert.False(open.GetProperty("responses").TryGetProperty("401", out _));

        var scheme = document.GetProperty("components").GetProperty("securitySchemes").GetProperty("session");
        Assert.Equal(
            ("apiKey", "cookie", "session"),
            (scheme.GetProperty("type").GetString(), scheme.GetProperty("in").GetString(), scheme.GetProperty("name").GetString()));
    }
}
