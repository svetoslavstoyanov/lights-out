using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// The shared error format, as agreed in specs/001-project-setup/contracts/errors.md and
/// data-model.md. The API has no endpoint that can fail in most of these ways, so the test host adds
/// some of its own. No database is needed.
/// </summary>
public class ErrorTests
{
    private const string Development = "Development";
    private const string Production = "Production";

    // As the web server sends it: the answer must carry the same trace ID.
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";

    // In texts that must never reach the caller.
    private const string Secret = "secret-text-qv8";

    private const string Profiles = "/api/v1/test-only/profiles";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task US4AS3UnknownAddressIsNotFound()
    {
        await using var api = new Api(Production);
        using var client = api.CreateClient();

        using var response = await client.GetAsync(Relative("/api/v1/nothing"), Cancel);

        await AssertErrorAsync(response, 404, "not_found");
    }

    // .NET's own text would name the property and repeat the limits.
    [Fact]
    public async Task US4AS3RuleWithoutACodeSendsInvalid()
    {
        await using var api = new Api(Production);
        using var client = api.CreateClient();
        using var content = new StringContent("""{"size":11}""", Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(Relative(Profiles), content, Cancel);

        var error = await AssertErrorAsync(response, 400, "validation_failed", withFieldErrors: true);
        var field = Assert.Single(error.GetProperty("errors").EnumerateObject());
        Assert.Equal("size", field.Name);
        Assert.Equal("invalid", Assert.Single(field.Value.EnumerateArray()).GetString());
    }

    [Theory]
    [InlineData(Development)]
    [InlineData(Production)]
    public async Task US4AS3UnexpectedFailureIsAnInternalErrorWithoutItsText(string environment)
    {
        await using var api = new Api(environment);
        using var client = api.CreateClient();

        using var response = await client.GetAsync(Relative("/api/v1/test-only/failure"), Cancel);

        await AssertErrorAsync(response, 500, "internal_error");
    }

    // An endpoint may answer with a status of its own, without saying anything else.
    [Theory]
    [InlineData(404, "not_found")]
    [InlineData(409, "request_failed")]
    [InlineData(503, "internal_error")]
    public async Task US4AS3ErrorStatusFromAnEndpointHasTheFormat(int status, string code)
    {
        await using var api = new Api(Production);
        using var client = api.CreateClient();

        using var response = await client.GetAsync(Relative($"/api/v1/test-only/status/{status}"), Cancel);

        await AssertErrorAsync(response, status, code);
    }

    // Without a caller's trace ID, the API makes one, and its log has the same.
    [Fact]
    public async Task US4AS3TraceIdOfAnErrorIsTheOneInTheLogs()
    {
        await using var api = new Api(Production);
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Remove("traceparent");

        using var response = await client.GetAsync(Relative("/api/v1/test-only/failure"), Cancel);

        var error = await ReadJsonAsync(response);
        Assert.True(error.TryGetProperty("traceId", out var field), $"no traceId in {error}");
        var traceId = field.GetString();
        Assert.Matches("^[0-9a-f]{32}$", traceId);
        Assert.NotEqual(new string('0', 32), traceId);
        Assert.Contains(api.Logs, line => line.Contains(traceId!, StringComparison.Ordinal));
    }

    private static Uri Relative(string address) => new(address, UriKind.Relative);

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(body.Length > 0, $"the answer with status {(int)response.StatusCode} has no body");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(body);
        return json.RootElement.Clone();
    }

    /// <summary>Checks everything that holds for every error and returns its JSON.</summary>
    private static async Task<JsonElement> AssertErrorAsync(
        HttpResponseMessage response,
        int status,
        string code,
        bool withFieldErrors = false)
    {
        Assert.Equal(status, (int)response.StatusCode);
        var error = await ReadJsonAsync(response);

        // Nothing else: no title, detail, exception or stack trace.
        string[] expected = withFieldErrors
            ? ["code", "errors", "status", "traceId"]
            : ["code", "status", "traceId"];
        Assert.Equal(
            expected,
            error.EnumerateObject().Select(field => field.Name).Order(StringComparer.Ordinal));
        Assert.Equal(status, error.GetProperty("status").GetInt32());
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.Equal(TraceId, error.GetProperty("traceId").GetString());

        var answer = $"{response.Headers}{response.Content.Headers}{error.GetRawText()}";
        Assert.DoesNotContain(Secret, answer, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", answer, StringComparison.OrdinalIgnoreCase);
        return error;
    }

    /// <summary>The request of the test endpoint. Its one rule names no code.</summary>
    public sealed class Profile
    {
        [Range(1, 10)]
        public int Size { get; init; } = 1;
    }

    private static void MapTestEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost(Profiles, (Profile profile) => Results.NoContent());
        app.MapGet("/api/v1/test-only/failure", IResult () => throw new InvalidOperationException(Secret));
        app.MapGet("/api/v1/test-only/status/{status:int}", (int status) => Results.StatusCode(status));
    }

    /// <summary>Adds the endpoints of the test after everything that the API sets up itself.</summary>
    private sealed class TestEndpoints : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                next(app);
                app.UseEndpoints(MapTestEndpoints);
            };
    }

    /// <summary>The real API with settings for tests and the endpoints of the test.</summary>
    private sealed class Api(string environment) : WebApplicationFactory<Program>
    {
        public ConcurrentQueue<string> Logs { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("PRODUCT_NAME", "Test Product");
            builder.UseSetting("PRODUCT_DOMAIN", "localhost");
            builder.UseSetting("SUPPORT_EMAIL", "support@example.com");
            builder.UseSetting("APP_VERSION", "1.2.3");
            // Nothing answers there, and no test asks.
            builder.UseSetting(
                "ConnectionStrings:Database",
                "Host=127.0.0.1;Port=1;Database=test;Username=test;Password=test");
            builder.ConfigureLogging(logging => logging.AddProvider(new Recorder(Logs)));
            builder.ConfigureServices(services =>
            {
                // .NET's own check of request models, for those of this project.
                services.AddValidation();
                services.AddSingleton<IStartupFilter, TestEndpoints>();
            });
        }

        protected override void ConfigureClient(HttpClient client)
        {
            base.ConfigureClient(client);
            client.Timeout = TimeSpan.FromSeconds(10);
            client.DefaultRequestHeaders.Add("traceparent", $"00-{TraceId}-00f067aa0ba902b7-01");
        }
    }

    private sealed class Recorder(ConcurrentQueue<string> lines) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) => lines.Enqueue(formatter(state, exception));

        public void Dispose()
        {
        }
    }
}
