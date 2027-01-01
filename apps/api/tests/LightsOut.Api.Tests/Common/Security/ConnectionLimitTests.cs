using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text;
using System.Text.Json;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Tests.Common.Security;

/// <summary>The database is shared, so each test has addresses of its own.</summary>
[Trait("Needs", "Docker")]
public class ConnectionLimitTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private const string Valid = """{"name":"long enough"}""";

    private readonly StoppedClock _clock = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public sealed record Request([property: MinLength(3, ErrorMessage = "too_short")] string Name);

    private static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/logins", (Request request) => Results.NoContent())
            .LimitEachConnection(limits => limits.Logins);
        endpoints.MapPost("/sign-ups", (Request request) => Results.NoContent())
            .LimitEachConnection(limits => limits.SignUps);
        endpoints.MapPost("/email-requests", (Request request) => Results.NoContent())
            .LimitEachConnection(limits => limits.EmailRequests);
        endpoints.MapPost("/taken", (Request request) => ApiErrors.InvalidFields(("name", "taken")))
            .LimitEachConnection(limits => limits.SignUps);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, string? body = Valid)
    {
        using var content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json");
        return await client.PostAsync(new Uri(path, UriKind.Relative), content, Cancel);
    }

    private static async Task<int> StatusOfAsync(HttpClient client, string path, string? body = Valid)
    {
        using var response = await SendAsync(client, path, body);
        return (int)response.StatusCode;
    }

    private async Task<List<SecurityRecord>> RecordsOfAsync(string address)
    {
        await using var data = database.Open();
        var ip = IPAddress.Parse(address);
        return await data.SecurityRecords.Where(record => record.IpAddress == ip)
            .OrderBy(record => record.Id).ToListAsync(Cancel);
    }

    private WebApplicationFactory<Program> Start(TestApi api, params (string, string)[] settings) =>
        api.WithEndpoints(MapEndpoints, _clock, settings);

    [Theory]
    [InlineData("/logins", "LIMIT_LOGINS", 30, 15)]
    [InlineData("/sign-ups", "LIMIT_SIGN_UPS", 10, 60)]
    [InlineData("/email-requests", "LIMIT_EMAIL_REQUESTS", 10, 60)]
    public async Task EachLimitHasItsNumberAndItsWindow(string path, string setting, int number, int minutes)
    {
        foreach (var (settings, allowed) in new[] { (Array.Empty<(string, string)>(), number), ([(setting, "2")], 2) })
        {
            await using var api = new TestApi(database.Port);
            await using var app = Start(api, settings);
            using var client = app.ConnectFrom("127.0.0.1", "192.0.2.1");
            for (var request = 0; request < allowed; request++)
            {
                Assert.Equal(204, await StatusOfAsync(client, path));
            }

            using var refused = await SendAsync(client, path);

            Assert.Equal(429, (int)refused.StatusCode);
            Assert.True(refused.Headers.CacheControl?.NoStore);
            Assert.Equal(TimeSpan.FromMinutes(minutes), refused.Headers.RetryAfter?.Delta);
            var error = JsonElement.Parse(await refused.Content.ReadAsStringAsync(Cancel));
            Assert.Equal("too_many_requests", error.GetProperty("code").GetString());
            Assert.Equal(minutes * 60, error.GetProperty("retryAfter").GetInt32());
            _clock.Advance(TimeSpan.FromMinutes(minutes));
            Assert.Equal(204, await StatusOfAsync(client, path));
        }
    }

    [Fact]
    public async Task TheThreeLimitsCountSeparately()
    {
        await using var api = new TestApi(database.Port);
        await using var app = Start(
            api, ("LIMIT_LOGINS", "1"), ("LIMIT_SIGN_UPS", "1"), ("LIMIT_EMAIL_REQUESTS", "1"));
        using var client = app.ConnectFrom("127.0.0.1", "192.0.2.2");

        foreach (var path in new[] { "/logins", "/sign-ups", "/email-requests" })
        {
            Assert.Equal(204, await StatusOfAsync(client, path));
            Assert.Equal(429, await StatusOfAsync(client, path));
        }
    }

    [Theory]
    [InlineData("""{"name":"no"}""")]
    [InlineData("not JSON")]
    [InlineData(null)]
    public async Task ARequestThatBreaksARuleOfTheModelDoesNotCount(string? body)
    {
        await using var api = new TestApi(database.Port);
        await using var app = Start(api, ("LIMIT_SIGN_UPS", "1"));
        using var client = app.ConnectFrom("127.0.0.1", "192.0.2.3");

        for (var request = 0; request < 3; request++)
        {
            Assert.Equal(400, await StatusOfAsync(client, "/sign-ups", body));
        }

        Assert.Equal(204, await StatusOfAsync(client, "/sign-ups"));
        Assert.Equal(429, await StatusOfAsync(client, "/sign-ups"));
        // Over the limit, the fields are still checked first.
        Assert.Equal(400, await StatusOfAsync(client, "/sign-ups", body));
    }

    [Fact]
    public async Task ARequestThatOnlyTheEndpointRefusesCounts()
    {
        await using var api = new TestApi(database.Port);
        await using var app = Start(api, ("LIMIT_SIGN_UPS", "1"));
        using var client = app.ConnectFrom("127.0.0.1", "192.0.2.4");

        Assert.Equal(400, await StatusOfAsync(client, "/taken"));
        Assert.Equal(429, await StatusOfAsync(client, "/taken"));
    }

    [Fact]
    public async Task AnIpv6ConnectionCountsByItsFirst64BitsAndIsRecordedWhole()
    {
        await using var api = new TestApi(database.Port);
        await using var app = Start(api, ("LIMIT_SIGN_UPS", "1"));
        using var one = app.ConnectFrom("127.0.0.1", "2001:db8:1:2::1");
        using var sameHome = app.ConnectFrom("127.0.0.1", "2001:db8:1:2:ffff:ffff:ffff:ffff");
        using var nextHome = app.ConnectFrom("127.0.0.1", "2001:db8:1:3::1");

        Assert.Equal(204, await StatusOfAsync(one, "/sign-ups"));
        Assert.Equal(429, await StatusOfAsync(sameHome, "/sign-ups"));
        Assert.Equal(429, await StatusOfAsync(one, "/sign-ups"));
        Assert.Equal(204, await StatusOfAsync(nextHome, "/sign-ups"));

        Assert.Single(await RecordsOfAsync("2001:db8:1:2:ffff:ffff:ffff:ffff"));
        Assert.Empty(await RecordsOfAsync("2001:db8:1:2::1"));
    }

    [Fact]
    public async Task ALimitIsRecordedOnceUntilItsWindowHasPassedSinceThatRecord()
    {
        const string Address = "192.0.2.5";
        await using var api = new TestApi(database.Port);
        await using var app = Start(api, ("LIMIT_LOGINS", "1"), ("LIMIT_SIGN_UPS", "1"));
        using var client = app.ConnectFrom("127.0.0.1", Address);
        await StatusOfAsync(client, "/logins");
        _clock.Advance(TimeSpan.FromMinutes(10));

        var refused = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => StatusOfAsync(client, "/logins")));

        Assert.All(refused, status => Assert.Equal(429, status));
        var first = Assert.Single(await RecordsOfAsync(Address));
        Assert.Equal(
            (SecurityRecordType.LimitReached, _clock.GetUtcNow(), null), (first.Type, first.At, first.AccountId));

        // The request that counted leaves the window, but the record is only 14 minutes old.
        _clock.Advance(TimeSpan.FromMinutes(14));
        Assert.Equal(204, await StatusOfAsync(client, "/logins"));
        Assert.Equal(429, await StatusOfAsync(client, "/logins"));
        Assert.Single(await RecordsOfAsync(Address));

        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(429, await StatusOfAsync(client, "/logins"));
        Assert.Equal(2, (await RecordsOfAsync(Address)).Count);

        // Another limit has records of its own.
        await StatusOfAsync(client, "/sign-ups");
        Assert.Equal(429, await StatusOfAsync(client, "/sign-ups"));
        Assert.Equal(3, (await RecordsOfAsync(Address)).Count);
    }

    [Fact]
    public async Task ARecordThatCannotBeSavedChangesOnlyTheLog()
    {
        const string Address = "192.0.2.6";
        // No database answers there.
        await using var api = new TestApi();
        await using var app = Start(api, ("LIMIT_SIGN_UPS", "1"));
        using var client = app.ConnectFrom("127.0.0.1", Address);
        await StatusOfAsync(client, "/sign-ups");

        using var refused = await SendAsync(client, "/sign-ups");

        Assert.Equal(429, (int)refused.StatusCode);
        Assert.Contains("too_many_requests", await refused.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
        var failure = Assert.Single(api.Logs.Lines, line => !line.StartsWith("Information", StringComparison.Ordinal));
        Assert.Contains("A reached limit could not be recorded", failure, StringComparison.Ordinal);
        Assert.Matches(@"\[traceId, [0-9a-f]{32}\]", failure);
        Assert.All(
            api.Logs.Lines.Where(line => !line.Contains("Microsoft.Hosting.Lifetime", StringComparison.Ordinal)),
            line =>
            {
                Assert.DoesNotContain(Address, line, StringComparison.Ordinal);
                Assert.DoesNotContain("127.0.0.1", line, StringComparison.Ordinal);
            });
    }
}
