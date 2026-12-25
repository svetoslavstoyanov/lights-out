using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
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

    // So that the other tests cannot pass or fail only because an endpoint of the test is wrong.
    [Fact]
    public async Task TheTestEndpointAcceptsAValidRequest()
    {
        await using var api = new Api(Development);
        using var client = api.CreateClient();

        using var response = await PostAsync(client, """{"displayName":"Ada","team":"Comet"}""");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Theory]
    [InlineData(Development, "/api/v1/nothing")]
    [InlineData(Production, "/api/v1/nothing")]
    [InlineData(Development, "/nothing")]
    [InlineData(Production, "/nothing")]
    public async Task US4AS3UnknownAddressIsNotFound(string environment, string address)
    {
        await using var api = new Api(environment);
        using var client = api.CreateClient();

        using var response = await client.GetAsync(Relative(address), Cancel);

        await AssertErrorAsync(response, 404, "not_found");
    }

    [Theory]
    [InlineData(Development)]
    [InlineData(Production)]
    public async Task US4AS3WrongMethodIsNotAllowed(string environment)
    {
        await using var api = new Api(environment);
        using var client = api.CreateClient();

        using var response = await client.PostAsync(Relative("/api/v1/status"), content: null, Cancel);

        await AssertErrorAsync(response, 405, "method_not_allowed");
        // As HTTP requires.
        Assert.Equal(["GET"], response.Content.Headers.Allow);
    }

    [Theory]
    [InlineData(Development, """{"displayName":""")]
    [InlineData(Production, """{"displayName":""")]
    [InlineData(Development, "")]
    [InlineData(Production, "")]
    public async Task US4AS3UnreadableBodyIsABadRequest(string environment, string body)
    {
        await using var api = new Api(environment);
        using var client = api.CreateClient();

        using var response = await PostAsync(client, body);

        await AssertErrorAsync(response, 400, "bad_request");
    }

    [Theory]
    [InlineData(Development)]
    [InlineData(Production)]
    public async Task US4AS3BodyOfTheWrongContentTypeIsUnsupported(string environment)
    {
        await using var api = new Api(environment);
        using var client = api.CreateClient();

        using var response = await PostAsync(client, "a name", "text/plain");

        await AssertErrorAsync(response, 415, "unsupported_media_type");
    }

    // The names are those of the JSON request, also where it differs from the property's name.
    [Theory]
    [InlineData(Development)]
    [InlineData(Production)]
    public async Task US4AS3InvalidFieldsAreListedWithTheirCodes(string environment)
    {
        await using var api = new Api(environment);
        using var client = api.CreateClient();

        using var response = await PostAsync(client, """{"displayName":"A","team":"Far too long"}""");

        var error = await AssertErrorAsync(response, 400, "validation_failed", withFieldErrors: true);
        Assert.Equal(["displayName: too_short", "team: too_long"], FieldsOf(error));
    }

    // .NET's own text would name the property and repeat the limits.
    [Theory]
    [InlineData(Development)]
    [InlineData(Production)]
    public async Task US4AS3RuleWithoutACodeSendsInvalid(string environment)
    {
        await using var api = new Api(environment);
        using var client = api.CreateClient();

        using var response = await PostAsync(client, """{"displayName":"Ada","team":"Comet","size":11}""");

        var error = await AssertErrorAsync(response, 400, "validation_failed", withFieldErrors: true);
        Assert.Equal(["size: invalid"], FieldsOf(error));
    }

    [Theory]
    [InlineData(Development)]
    [InlineData(Production)]
    public async Task US4AS3FieldsInsideOthersAndInListsHaveTheNamesOfTheRequest(string environment)
    {
        await using var api = new Api(environment);
        using var client = api.CreateClient();

        using var response = await PostAsync(
            client,
            """
            {"displayName":"Ada","team":"Comet",
             "base":{"city":"Far too long"},
             "drivers":[{"nick":"Ada"},{"nick":"A"}]}
            """);

        var error = await AssertErrorAsync(response, 400, "validation_failed", withFieldErrors: true);
        Assert.Equal(["base.city: too_long", "drivers[1].nick: too_short"], FieldsOf(error));
    }

    // Also a number written as text, which ASP.NET Core would read by default.
    [Theory]
    [InlineData(Development, """{"displayName":7}""")]
    [InlineData(Production, """{"displayName":7}""")]
    [InlineData(Development, """{"size":"7"}""")]
    [InlineData(Production, """{"size":"7"}""")]
    public async Task US4AS3ValueOfTheWrongJsonTypeIsABadRequest(string environment, string body)
    {
        await using var api = new Api(environment);
        using var client = api.CreateClient();

        using var response = await PostAsync(client, body);

        await AssertErrorAsync(response, 400, "bad_request");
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
    [InlineData(Development, 404, "not_found")]
    [InlineData(Production, 404, "not_found")]
    [InlineData(Development, 409, "request_failed")]
    [InlineData(Production, 409, "request_failed")]
    [InlineData(Development, 503, "internal_error")]
    [InlineData(Production, 503, "internal_error")]
    public async Task US4AS3ErrorStatusFromAnEndpointHasTheFormat(string environment, int status, string code)
    {
        await using var api = new Api(environment);
        using var client = api.CreateClient();

        using var response = await client.GetAsync(Relative($"/api/v1/test-only/status/{status}"), Cancel);

        await AssertErrorAsync(response, status, code);
    }

    [Theory]
    [InlineData(Development)]
    [InlineData(Production)]
    public async Task US4AS3TitleAndDetailOfAnEndpointAreNotSent(string environment)
    {
        await using var api = new Api(environment);
        using var client = api.CreateClient();

        using var response = await client.GetAsync(Relative("/api/v1/test-only/described"), Cancel);

        await AssertErrorAsync(response, 409, "request_failed");
    }

    // Without a caller's trace ID, the API makes one, and its log has the same.
    [Theory]
    [InlineData(Development)]
    [InlineData(Production)]
    public async Task US4AS3TraceIdOfAnErrorIsTheOneInTheLogs(string environment)
    {
        await using var api = new Api(environment);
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

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string body,
        string contentType = "application/json")
    {
        using var content = new StringContent(body, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return await client.PostAsync(Relative(Profiles), content, Cancel);
    }

    /// <summary>Each invalid field with its codes, in the order of the names.</summary>
    private static IEnumerable<string> FieldsOf(JsonElement error) =>
        error.GetProperty("errors").EnumerateObject()
            .OrderBy(field => field.Name, StringComparer.Ordinal)
            .Select(field =>
                $"{field.Name}: {string.Join(", ", field.Value.EnumerateArray().Select(code => code.GetString()))}");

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

    /// <summary>The request of the test endpoint. Each rule but one names the code of its field.</summary>
    public sealed class Profile
    {
        [MinLength(3, ErrorMessage = "too_short")]
        public string DisplayName { get; init; } = "";

        [JsonPropertyName("team")]
        [MaxLength(5, ErrorMessage = "too_long")]
        public string TeamName { get; init; } = "";

        // Without a code.
        [Range(1, 10)]
        public int Size { get; init; } = 1;

        [JsonPropertyName("base")]
        public Place HomeBase { get; init; } = new();

        public List<Driver> Drivers { get; init; } = [];
    }

    public sealed class Place
    {
        [JsonPropertyName("city")]
        [MaxLength(5, ErrorMessage = "too_long")]
        public string CityName { get; init; } = "";
    }

    public sealed class Driver
    {
        [JsonPropertyName("nick")]
        [MinLength(3, ErrorMessage = "too_short")]
        public string ShortName { get; init; } = "";
    }

    private static void MapTestEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost(Profiles, (Profile profile) => Results.NoContent());
        app.MapGet("/api/v1/test-only/failure", IResult () => throw new InvalidOperationException(Secret));
        app.MapGet("/api/v1/test-only/status/{status:int}", (int status) => Results.StatusCode(status));
        app.MapGet(
            "/api/v1/test-only/described",
            () => Results.Problem(
                title: Secret,
                detail: Secret,
                instance: Secret,
                statusCode: StatusCodes.Status409Conflict));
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
