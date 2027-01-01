using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace LightsOut.Api.Tests.Common.Logging;

public class RequestLogTests
{
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
    private const string Hidden = "hidden7f3a";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static HttpRequestMessage Request(HttpMethod method, string path, HttpContent? body)
    {
        var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = body };
        request.Headers.Add("traceparent", $"00-{TraceId}-00f067aa0ba902b7-01");
        return request;
    }

    [Fact]
    public async Task ARequestIsOneJsonLineWithItsTraceIdAndNoHeaderQueryStringOrBody()
    {
        await using var api = await ApiProcess.StartAsync();
        using var client = new HttpClient { BaseAddress = api.Address };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Hidden);
        client.DefaultRequestHeaders.Add("Cookie", $"session={Hidden}");

        using var request = Request(HttpMethod.Get, $"/api/v1/status?token={Hidden}", null);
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

        using var unreadable = Request(
            HttpMethod.Post, "/api/v1/sessions", new StringContent($"{{ {Hidden}", Encoding.UTF8, "application/json"));
        using var refused = await client.SendAsync(unreadable, Cancel);
        await api.WaitAsync(() => api.Requests.Length > 1);

        Assert.Equal(400, api.Requests[1].GetProperty("status").GetInt32());
        Assert.All(api.Lines, one =>
        {
            Assert.Equal(JsonValueKind.Object, JsonElement.Parse(one).ValueKind);
            Assert.DoesNotContain(Hidden, one, StringComparison.Ordinal);
        });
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
