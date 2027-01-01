using LightsOut.Api.Tests.Features.Sessions;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json;
using System.Text;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Sessions.Services;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace LightsOut.Api.Tests.Common.Security;

/// <summary>The database is shared, so each test has accounts of its own.</summary>
[Trait("Needs", "Docker")]
public class AccountLimitTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private const string Valid = """{"name":"long enough"}""";
    private const string Address = "192.0.2.1";

    private readonly StoppedClock _clock = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public sealed record Request([property: MinLength(3, ErrorMessage = "too_short")] string Name);

    private static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapApiGroup();
        group.MapPost("/limited", (Request request) => Results.NoContent())
            .LimitEachAccount(limits => limits.NameChanges);
        group.MapPost("/free", (Request request) => Results.NoContent());
    }

    private WebApplicationFactory<Program> Start(TestApi api, string? limit = null) =>
        api.WithEndpoints(MapEndpoints, _clock, limit is null ? [] : [("LIMIT_NAME_CHANGES", limit)]);

    /// <summary>A new account, and the keys of its sessions.</summary>
    private async Task<(Guid Account, string[] Keys)> LogInAsync(int sessions = 1)
    {
        var account = TestDatabase.NewAccount();
        account.Id = Guid.NewGuid();
        await using var data = database.Open();
        data.Users.Add(account);
        var store = new TestSessions(_clock);
        string[] keys = [.. Enumerable.Range(0, sessions).Select(_ => store.Add(data, account.Id, stayLoggedIn: true))];
        await data.SaveChangesAsync(Cancel);
        return (account.Id, keys);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        WebApplicationFactory<Program> app, string? key, string body = Valid, string path = "limited", string from = Address)
    {
        using var client = app.ConnectFrom("127.0.0.1", from);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/v1/{path}", UriKind.Relative))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (key is not null)
        {
            request.Headers.Add("Cookie", $"session={key}");
        }

        return await client.SendAsync(request, Cancel);
    }

    private static async Task<int> StatusOfAsync(
        WebApplicationFactory<Program> app, string? key, string body = Valid, string path = "limited", string from = Address)
    {
        using var response = await SendAsync(app, key, body, path, from);
        return (int)response.StatusCode;
    }

    private async Task<List<SecurityRecord>> RecordsOfAsync(Guid account)
    {
        await using var data = database.Open();
        return await data.SecurityRecords.Where(record => record.AccountId == account)
            .OrderBy(record => record.Id).ToListAsync(Cancel);
    }

    [Theory]
    [InlineData(null, 10)]
    [InlineData("2", 2)]
    public async Task AnAccountHasItsNumberOfRequestsInAnHour(string? setting, int allowed)
    {
        await using var api = new TestApi(database.Port);
        await using var app = Start(api, setting);
        var key = (await LogInAsync()).Keys[0];
        Assert.Equal(204, await StatusOfAsync(app, key));
        _clock.Advance(TimeSpan.FromMinutes(20));
        for (var request = 1; request < allowed; request++)
        {
            Assert.Equal(204, await StatusOfAsync(app, key));
        }

        using var refused = await SendAsync(app, key);

        Assert.Equal(429, (int)refused.StatusCode);
        Assert.Equal("application/problem+json", refused.Content.Headers.ContentType?.MediaType);
        Assert.True(refused.Headers.CacheControl?.NoStore);
        Assert.Equal(TimeSpan.FromMinutes(40), refused.Headers.RetryAfter?.Delta);
        var error = JsonElement.Parse(await refused.Content.ReadAsStringAsync(Cancel));
        Assert.Equal("too_many_requests", error.GetProperty("code").GetString());
        Assert.Equal(40 * 60, error.GetProperty("retryAfter").GetInt32());

        // The refused request took no place, so exactly the first one is free again.
        _clock.Advance(TimeSpan.FromMinutes(40));
        Assert.Equal(204, await StatusOfAsync(app, key));
        Assert.Equal(429, await StatusOfAsync(app, key));
    }

    [Theory]
    [InlineData("""{"name":"no"}""")]
    [InlineData("not JSON")]
    [InlineData("")]
    public async Task ARequestWithAWrongBodyCountsAndIsRefusedBeforeItsBodyIsChecked(string body)
    {
        await using var api = new TestApi(database.Port);
        await using var app = Start(api, "2");
        var key = (await LogInAsync()).Keys[0];

        Assert.Equal(400, await StatusOfAsync(app, key, body));
        Assert.Equal(400, await StatusOfAsync(app, key, body));

        Assert.Equal(429, await StatusOfAsync(app, key));
        Assert.Equal(429, await StatusOfAsync(app, key, body));
    }

    [Fact]
    public async Task ARequestWithoutASessionDoesNotCount()
    {
        await using var api = new TestApi(database.Port);
        await using var app = Start(api, "1");
        var key = (await LogInAsync()).Keys[0];

        foreach (var other in new[] { null, null, new string('A', 43), new string('A', 43) })
        {
            Assert.Equal(401, await StatusOfAsync(app, other));
        }

        Assert.Equal(204, await StatusOfAsync(app, key));
        // Over the limit too, a request without a session learns only that.
        Assert.Equal(429, await StatusOfAsync(app, key));
        Assert.Equal(401, await StatusOfAsync(app, null));
    }

    [Fact]
    public async Task TheLimitBelongsToTheAccountAndNotToItsSessionOrConnection()
    {
        await using var api = new TestApi(database.Port);
        await using var app = Start(api, "2");
        var keys = (await LogInAsync(sessions: 2)).Keys;
        var other = (await LogInAsync()).Keys[0];

        Assert.Equal(204, await StatusOfAsync(app, keys[0]));
        Assert.Equal(204, await StatusOfAsync(app, keys[1], from: "192.0.2.2"));

        Assert.Equal(429, await StatusOfAsync(app, keys[0], from: "192.0.2.3"));
        Assert.Equal(429, await StatusOfAsync(app, keys[1]));
        Assert.Equal(204, await StatusOfAsync(app, other));
    }

    [Fact]
    public async Task RequestsAtTheSameMomentCannotPassTheLimitTogether()
    {
        await using var api = new TestApi(database.Port);
        await using var app = Start(api);
        var key = (await LogInAsync()).Keys[0];

        var answers = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => StatusOfAsync(app, key)));

        Assert.Equal(10, answers.Count(status => status == 204));
        Assert.Equal(15, answers.Count(status => status == 429));
    }

    [Fact]
    public async Task AReachedLimitIsRecordedOnceInAnHourWithTheAccount()
    {
        await using var api = new TestApi(database.Port);
        await using var app = Start(api, "1");
        var (account, keys) = await LogInAsync();
        Assert.Equal(204, await StatusOfAsync(app, keys[0]));
        Assert.Empty(await RecordsOfAsync(account));

        Assert.Equal(429, await StatusOfAsync(app, keys[0], from: "192.0.2.4"));
        Assert.Equal(429, await StatusOfAsync(app, keys[0], from: "192.0.2.5"));

        var record = Assert.Single(await RecordsOfAsync(account));
        Assert.Equal(
            (SecurityRecordType.LimitReached, _clock.GetUtcNow(), IPAddress.Parse("192.0.2.4")),
            (record.Type, record.At, record.IpAddress));

        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(204, await StatusOfAsync(app, keys[0]));
        Assert.Equal(429, await StatusOfAsync(app, keys[0]));
        Assert.Equal(2, (await RecordsOfAsync(account)).Count);
    }

    [Fact]
    public async Task AnEndpointWithoutTheLimitNeitherCountsNorRefuses()
    {
        await using var api = new TestApi(database.Port);
        await using var app = Start(api, "1");
        var key = (await LogInAsync()).Keys[0];

        Assert.Equal(204, await StatusOfAsync(app, key, path: "free"));
        Assert.Equal(204, await StatusOfAsync(app, key));
        Assert.Equal(429, await StatusOfAsync(app, key));
        Assert.Equal(204, await StatusOfAsync(app, key, path: "free"));
    }

    // As agreed in contracts/openapi.yaml.
    [Fact]
    public async Task TheRefusalIsDescribed()
    {
        await using var api = new TestApi(database.Port);
        await using var app = Start(api);
        var provider = app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");

        var text = await (await provider.GetOpenApiDocumentAsync(Cancel)).SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, Cancel);

        var refusal = JsonElement.Parse(text).GetProperty("paths").GetProperty("/api/v1/limited").GetProperty("post")
            .GetProperty("responses").GetProperty("429");
        Assert.Equal("too_many_requests", refusal.GetProperty("description").GetString());
        Assert.True(refusal.GetProperty("headers").TryGetProperty("Retry-After", out _));
        Assert.True(refusal.GetProperty("content").TryGetProperty("application/problem+json", out _));
    }
}
