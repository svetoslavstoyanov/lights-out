using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LightsOut.Api.Common.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Common.Errors;

/// <summary>What the acceptance tests of contracts/errors.md leave open, and the logs of a failure.</summary>
public class ApiErrorTests
{
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
    private const string Hidden = "hidden7f3a";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public sealed class Team
    {
        [MinLength(3, ErrorMessage = "too_short")]
        public string Name { get; init; } = "long enough";

        public int Size { get; init; } = 1;

        [JsonPropertyName("base")]
        public Place HomeBase { get; init; } = new();

        public List<Driver> Drivers { get; init; } = [];
    }

    public sealed class Place
    {
        [MaxLength(5, ErrorMessage = "too_long")]
        public string CityName { get; init; } = "";
    }

    public sealed record Driver(
        [property: JsonPropertyName("nick")][MinLength(3, ErrorMessage = "too_short")] string ShortName);

    /// <summary>Adds the endpoints of the test after everything that the API sets up itself.</summary>
    private sealed class TestEndpoints : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                next(app);
                app.UseEndpoints(endpoints =>
                {
                    endpoints.MapPost("/teams", (Team team) => Results.NoContent());
                    endpoints.MapPost(
                        "/teams/{name}",
                        ([MinLength(3, ErrorMessage = "too_short")] string name, Team team) => Results.NoContent());
                    endpoints.MapPost("/drivers", (List<Driver> drivers) => Results.NoContent());
                    endpoints.MapGet("/count", ([Range(1, 10)] int maxCount) => Results.NoContent());
                    endpoints.MapGet("/refused", () => ApiErrors.Problem(401, "invalid_credentials"));
                    // As code without an endpoint of its own does it, such as a limit for all of them.
                    endpoints.MapGet("/limited/{seconds}", (double seconds, HttpContext context) =>
                        ApiErrors.TooManyRequests("login_locked", TimeSpan.FromSeconds(seconds)).ExecuteAsync(context));
                    endpoints.MapPost("/taken", (Team team) => ApiErrors.InvalidFields(
                        (nameof(Team.Name), "taken"), (nameof(Team.HomeBase), "outdated")));
                    endpoints.MapGet("/fails/{id}", string (string id) =>
                        throw new InvalidOperationException(id, new FormatException(id)));
                    endpoints.MapGet("/fails-late/{id}", async (string id, HttpResponse response) =>
                    {
                        await response.WriteAsync("The first part");
                        await response.Body.FlushAsync();
                        throw new InvalidOperationException(id);
                    });
                });
            };
    }

    private static WebApplicationFactory<Program> WithTestEndpoints(TestApi api, string environment) =>
        api.WithWebHostBuilder(builder => builder
            .UseEnvironment(environment)
            // Any free port, for the tests with the real web server.
            .UseSetting(WebHostDefaults.ServerUrlsKey, "http://127.0.0.1:0")
            .ConfigureServices(services =>
            {
                // .NET's own check of these endpoints. The API has one of its own, for controllers.
                services.AddValidation();
                services.AddSingleton<IStartupFilter, TestEndpoints>();
            }));

    private static async Task<(HttpResponseMessage Response, string Body)> SendAsync(
        HttpMethod method, string path, string? body = null, string? accept = null, string environment = "Production")
    {
        await using var api = new TestApi();
        await using var app = WithTestEndpoints(api, environment);
        using var client = app.CreateClient();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Add("traceparent", $"00-{TraceId}-00f067aa0ba902b7-01");
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        if (accept is not null)
        {
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        }

        var response = await client.SendAsync(request, Cancel);
        return (response, await response.Content.ReadAsStringAsync(Cancel));
    }

    private static string Error(int status, string code, string errors = "") =>
        $$"""{"status":{{status}},"code":"{{code}}","traceId":"{{TraceId}}"{{errors}}}""";

    [Theory]
    [InlineData("/teams", """{"base":{"cityName":"Far too long"}}""", "base.cityName", "too_long")]
    [InlineData("/teams", """{"drivers":[{"nick":"Ada"},{"nick":"A"}]}""", "drivers[1].nick", "too_short")]
    // A list without a name of its own has the name of the endpoint's parameter.
    [InlineData("/drivers", """[{"nick":"A"}]""", "drivers[0].nick", "too_short")]
    public async Task AFieldInsideAnotherHasTheNamesOfTheRequest(string path, string request, string field, string code)
    {
        var (_, body) = await SendAsync(HttpMethod.Post, path, request);

        Assert.Equal(Error(400, "validation_failed", $$""","errors":{"{{field}}":["{{code}}"]}"""), body);
    }

    [Fact]
    public async Task AnInvalidValueInTheAddressHasItsName()
    {
        var (_, body) = await SendAsync(HttpMethod.Get, "/count?maxCount=11");

        Assert.Equal(Error(400, "validation_failed", ""","errors":{"maxCount":["invalid"]}"""), body);
    }

    [Fact]
    public async Task TheSameNameInTheAddressAndTheBodyIsOneField()
    {
        var (_, body) = await SendAsync(HttpMethod.Post, "/teams/A", """{"name":"B"}""");

        Assert.Equal(Error(400, "validation_failed", ""","errors":{"name":["too_short","too_short"]}"""), body);
    }

    [Fact]
    public async Task ATextThatIsNoNumberIsABadRequest()
    {
        var (response, body) = await SendAsync(HttpMethod.Post, "/teams", """{"size":"many"}""");

        Assert.Equal(400, (int)response.StatusCode);
        Assert.Equal(Error(400, "bad_request"), body);
    }

    [Fact]
    public async Task AnEndpointChoosesTheCode()
    {
        var (response, body) = await SendAsync(HttpMethod.Get, "/refused");

        Assert.Equal(401, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
        Assert.Equal(Error(401, "invalid_credentials"), body);
        Assert.Null(response.Headers.RetryAfter);
    }

    [Fact]
    public async Task AnEndpointChoosesTheCodesOfFields()
    {
        var (response, body) = await SendAsync(HttpMethod.Post, "/taken", "{}");

        Assert.Equal(400, (int)response.StatusCode);
        Assert.Equal(
            Error(400, "validation_failed", ""","errors":{"name":["taken"],"base":["outdated"]}"""), body);
    }

    [Theory]
    [InlineData("900", 900)]
    // Rounded up, because a caller who comes back too early is refused again.
    [InlineData("1.2", 2)]
    [InlineData("0", 1)]
    [InlineData("-5", 1)]
    public async Task ALimitTellsTheSecondsToWaitInTheHeaderAndTheBody(string wait, int seconds)
    {
        var (response, body) = await SendAsync(HttpMethod.Get, $"/limited/{wait}");

        Assert.Equal(429, (int)response.StatusCode);
        Assert.Equal([$"{seconds}"], response.Headers.GetValues("Retry-After"));
        Assert.Equal(Error(429, "login_locked", $$""","retryAfter":{{seconds}}"""), body);
    }

    [Fact]
    public async Task AWrongMethodKeepsTheAllowHeader()
    {
        var (response, body) = await SendAsync(HttpMethod.Post, "/api/v1/status");

        Assert.Equal(["GET"], response.Content.Headers.Allow);
        Assert.Equal(Error(405, "method_not_allowed"), body);
    }

    // By default, ASP.NET Core sends plain text to a caller that does not ask for JSON.
    [Theory]
    [InlineData("/unknown", 404, "not_found")]
    [InlineData("/fails/1", 500, "internal_error")]
    [InlineData("/count?maxCount=11", 400, "validation_failed", ""","errors":{"maxCount":["invalid"]}""")]
    public async Task TheFormatDoesNotDependOnTheAcceptHeader(string path, int status, string code, string errors = "")
    {
        foreach (var environment in new[] { "Development", "Production" })
        {
            var (response, body) = await SendAsync(HttpMethod.Get, path, accept: "text/html", environment: environment);

            Assert.Equal(status, (int)response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Equal(Error(status, code, errors), body);
        }
    }

    [Fact]
    public async Task ACallerWithAnUnusableTraceIdGetsANewOne()
    {
        await using var api = new TestApi();
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Add("traceparent", Hidden);
        client.DefaultRequestHeaders.Add("Request-Id", Hidden);

        var body = await (await client.GetAsync(new Uri("/unknown", UriKind.Relative), Cancel)).Content
            .ReadAsStringAsync(Cancel);

        var traceId = JsonElement.Parse(body).GetProperty("traceId").GetString();
        Assert.Matches("^(?!0{32})[0-9a-f]{32}$", traceId);
    }

    // With the real web server, because it writes lines about failures too.
    [Theory]
    [InlineData("Development", "/fails", 500)]
    [InlineData("Production", "/fails", 500)]
    // The status is already sent, so only the end of the connection tells the caller.
    [InlineData("Development", "/fails-late", 200)]
    [InlineData("Production", "/fails-late", 200)]
    public async Task AFailureIsLoggedOnceWithoutItsMessage(string environment, string path, int status)
    {
        await using var api = new TestApi();
        await using var app = WithTestEndpoints(api, environment);
        app.UseKestrel();
        using var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("traceparent", $"00-{TraceId}-00f067aa0ba902b7-01");

        var request = client.GetAsync(new Uri($"{path}/{Hidden}", UriKind.Relative), Cancel);
        if (status == 500)
        {
            using var response = await request;
            Assert.Equal(status, (int)response.StatusCode);
        }
        else
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => request);
        }

        // Also waits for the lines that the web server writes at the end.
        await app.DisposeAsync();
        var line = Assert.Single(api.Logs.Lines, line => line.Contains("[durationMs, ", StringComparison.Ordinal));
        Assert.Contains($"[route, {path}/{{id}}] [status, {status}]", line, StringComparison.Ordinal);
        var failure = Assert.Single(api.Logs.Lines, line => line.StartsWith("Error", StringComparison.Ordinal));
        Assert.Contains(TraceId, failure, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException", failure, StringComparison.Ordinal);
        Assert.Contains("ApiErrorTests.cs:line", failure, StringComparison.Ordinal);
        if (status == 500)
        {
            Assert.Contains("System.FormatException", failure, StringComparison.Ordinal);
        }

        Assert.All(api.Logs.Lines, line => Assert.DoesNotContain(Hidden, line, StringComparison.Ordinal));
    }
}
