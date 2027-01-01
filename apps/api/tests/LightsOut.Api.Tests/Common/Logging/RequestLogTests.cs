using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LightsOut.Api.Common.Logging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;

namespace LightsOut.Api.Tests.Common.Logging;

public partial class RequestLogTests
{
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
    private const string Hidden = "hidden7f3a";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static HttpRequestMessage Request(HttpMethod method, string path, HttpContent? body = null)
    {
        var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = body };
        request.Headers.Add("traceparent", $"00-{TraceId}-00f067aa0ba902b7-01");
        return request;
    }

    [Fact]
    public async Task ARequestIsOneJsonLineWithTheTraceIdItCameWith()
    {
        await using var api = await ApiProcess.StartAsync();
        using var client = new HttpClient { BaseAddress = api.Address };

        using var request = Request(HttpMethod.Get, "/api/v1/status");
        var watch = Stopwatch.StartNew();
        using var response = await client.SendAsync(request, Cancel);
        await api.WaitAsync(() => api.Requests.Length > 0);
        var longest = watch.Elapsed.TotalMilliseconds;

        var line = Assert.Single(api.Requests);
        Assert.Equal("GET", line.GetProperty("method").GetString());
        Assert.Equal("/api/v1/status", line.GetProperty("route").GetString());
        Assert.Equal(200, line.GetProperty("status").GetInt32());
        // No fixed limit: the first request of a new process can take many seconds on a busy computer.
        Assert.InRange(line.GetProperty("durationMs").GetDouble(), 0.001, longest);
        Assert.Equal(TraceId, line.GetProperty("traceId").GetString());
        // The reason why the database is unavailable can be found with the same ID.
        Assert.Contains(api.Lines, one => one.Contains("Warning", StringComparison.Ordinal)
            && one.Contains(TraceId, StringComparison.Ordinal));
        Assert.All(api.Lines, one => Assert.Equal(JsonValueKind.Object, JsonElement.Parse(one).ValueKind));
    }

    /// <summary>The logged time lies between that of the endpoint and that of the caller, however busy the computer is.</summary>
    [Fact]
    public async Task TheDurationIsTheRealOneInMilliseconds()
    {
        var (app, logs) = await StartWithTestEndpointsAsync("Production");
        await using var _ = app;
        var shortest = 0.0;
        app.MapGet("/slow", async () =>
        {
            var inside = Stopwatch.StartNew();
            await Task.Delay(200, Cancel);
            shortest = inside.Elapsed.TotalMilliseconds;
        });
        using var client = app.GetTestClient();

        var outside = Stopwatch.StartNew();
        using var response = await client.SendAsync(Request(HttpMethod.Get, "/slow"), Cancel);
        var longest = outside.Elapsed.TotalMilliseconds;

        var line = Assert.Single(logs.Lines, one => one.Contains("[route, /slow] [status, 200]", StringComparison.Ordinal));
        var duration = double.Parse(DurationMs().Match(line).Groups[1].Value, CultureInfo.CurrentCulture);
        Assert.InRange(duration, shortest, longest);
    }

    [GeneratedRegex(@"\[durationMs, ([^\]]+)\]")]
    private static partial Regex DurationMs();

    [Fact]
    public async Task NoHeaderBodyOrQueryStringIsLogged()
    {
        await using var api = await ApiProcess.StartAsync();
        using var client = new HttpClient { BaseAddress = api.Address };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Hidden);
        client.DefaultRequestHeaders.Add("Cookie", $"session={Hidden}");
        client.DefaultRequestHeaders.Add("X-Test", Hidden);
        var requests = new[] { "/api/v1/status", $"/unknown/{Hidden}" }.SelectMany(path => new[]
        {
            Request(HttpMethod.Get, $"{path}?token={Hidden}"),
            Request(HttpMethod.Post, path, new StringContent($"password={Hidden}")),
            Request(HttpMethod.Post, path, new StringContent($"{{ {Hidden}", Encoding.UTF8, "application/json")),
        }).ToArray();

        foreach (var request in requests)
        {
            using var response = await client.SendAsync(request, Cancel);
        }

        await api.WaitAsync(() => api.Requests.Length == requests.Length);
        Assert.All(api.Lines, line => Assert.DoesNotContain(Hidden, line, StringComparison.Ordinal));
        Assert.Equal(
            [200, 405, 405, 404, 404, 404],
            api.Requests.Select(line => line.GetProperty("status").GetInt32()));
    }

    /// <summary>An app with the logs of the API and endpoints that only this test has.</summary>
    private static async Task<(WebApplication App, RecordedLogs Logs)> StartWithTestEndpointsAsync(string environment)
    {
        var logs = new RecordedLogs();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.AddLogs();
        builder.Logging.AddProvider(logs);
        var app = builder.Build();
        app.UseRequestLog();
        app.MapGet("/items/{id:int}", (int id, int count) => id + count);
        app.MapPost("/items", (Item item) => item);
        app.MapGet("/fails", string () => throw new InvalidOperationException("It fails"));
        await app.StartAsync(Cancel);
        return (app, logs);
    }

    private sealed record Item(int Count);

    // In development, ASP.NET Core would otherwise log the value that it cannot read.
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task ValuesThatCannotBeReadAreNotLogged(string environment)
    {
        var (app, logs) = await StartWithTestEndpointsAsync(environment);
        await using var _ = app;
        using var client = app.GetTestClient();

        using var query = await client.SendAsync(Request(HttpMethod.Get, $"/items/7?count={Hidden}"), Cancel);
        using var body = await client.SendAsync(
            Request(HttpMethod.Post, "/items", new StringContent($"{{\"count\":\"{Hidden}\"}}", Encoding.UTF8, "application/json")),
            Cancel);

        Assert.Contains(logs.Lines, line => line.Contains("[route, /items/{id:int}] [status, 400]", StringComparison.Ordinal));
        Assert.Contains(logs.Lines, line => line.Contains("[route, /items] [status, 400]", StringComparison.Ordinal));
        Assert.All(logs.Lines, line => Assert.DoesNotContain(Hidden, line, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARequestThatFailsIsLoggedWithStatus500()
    {
        var (app, logs) = await StartWithTestEndpointsAsync("Production");
        await using var _ = app;
        using var client = app.GetTestClient();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.SendAsync(Request(HttpMethod.Get, "/fails"), Cancel));

        Assert.Contains(logs.Lines, line => line.Contains("[route, /fails] [status, 500]", StringComparison.Ordinal));
    }

    /// <summary>Reading a link fails here, because no database answers. Entity Framework logs that too.</summary>
    [Fact]
    public async Task AFailedQueryIsLoggedOnceAndWithoutTheServerOfTheDatabase()
    {
        await using var api = new TestApi();
        using var client = api.CreateClient();
        var token = new string('a', 43);

        using var request = Request(
            HttpMethod.Post,
            "/api/v1/email-link-checks",
            JsonContent.Create(new { token, purpose = "confirmEmail" }));
        using var response = await client.SendAsync(request, Cancel);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var failure = Assert.Single(api.Logs.Lines, line => line.StartsWith("Error ", StringComparison.Ordinal));
        Assert.Contains($"Unexpected failure, trace ID {TraceId}: ", failure, StringComparison.Ordinal);
        Assert.Contains("NpgsqlException", failure, StringComparison.Ordinal);
        Assert.All(api.Logs.Lines, line => Assert.DoesNotContain("127.0.0.1", line, StringComparison.Ordinal));
    }
}
