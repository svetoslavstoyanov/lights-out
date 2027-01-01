using System.Net.Http.Json;
using System.Text.Json;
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

    /// <summary>Adds the endpoints of the test after everything that the API sets up itself.</summary>
    private sealed class TestEndpoints : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                next(app);
                app.UseEndpoints(endpoints =>
                {
                    // As code without an endpoint of its own does it, such as a limit for all of them.
                    endpoints.MapGet("/limited/{seconds}", (double seconds, HttpContext context) =>
                        ApiErrors.TooManyRequests("login_locked", TimeSpan.FromSeconds(seconds)).ExecuteAsync(context));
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
            .ConfigureServices(services => services.AddSingleton<IStartupFilter, TestEndpoints>()));

    [Theory]
    [InlineData("900", 900)]
    // Rounded up, because a caller who comes back too early is refused again.
    [InlineData("1.2", 2)]
    [InlineData("0", 1)]
    [InlineData("-5", 1)]
    public async Task ALimitTellsTheSecondsToWaitInTheHeaderAndTheBody(string wait, int seconds)
    {
        await using var api = new TestApi();
        await using var app = WithTestEndpoints(api, "Production");
        using var client = app.CreateClient();

        using var response = await client.GetAsync(new Uri($"/limited/{wait}", UriKind.Relative), Cancel);

        Assert.Equal(429, (int)response.StatusCode);
        Assert.Equal([$"{seconds}"], response.Headers.GetValues("Retry-After"));
        var error = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal(("login_locked", seconds), (error.GetProperty("code").GetString(), error.GetProperty("retryAfter").GetInt32()));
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
