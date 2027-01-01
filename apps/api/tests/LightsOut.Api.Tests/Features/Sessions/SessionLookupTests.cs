using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Features.Sessions.Services;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Tests.Features.Sessions;

/// <summary>What a request with a session cookie gets from a private and a public endpoint.</summary>
[Trait("Needs", "Docker")]
public sealed class SessionLookupTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private static readonly TimeSpan Moment = TimeSpan.FromMilliseconds(1);
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private readonly StoppedClock _clock = new();
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public SessionLookupTests(TestDatabase database)
    {
        _database = database;
        _api = new TestApi(database.Port);
        _app = _api.WithEndpoints(MapEndpoints, _clock);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
    }

    private static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapApiGroup();
        group.MapGet("/private", (HttpContext http) => SignedInPlayer.AccountOf(http.User).ToString());
        group.MapGet("/public", () => "public").AllowAnonymous();
    }

    private static TimeSpan IdleTimeOf(bool stayLoggedIn) => stayLoggedIn ? TimeSpan.FromDays(14) : TimeSpan.FromHours(24);

    /// <summary>A new session of a new account.</summary>
    private async Task<(string Key, Guid Account)> StartAsync(bool stayLoggedIn = false)
    {
        var account = TestDatabase.NewAccount();
        account.Id = Guid.NewGuid();
        await using var data = _database.Open();
        data.Users.Add(account);
        var key = new TestSessions(_clock).Add(data, account.Id, stayLoggedIn);
        await data.SaveChangesAsync(Cancel);
        return (key, account.Id);
    }

    private async Task<Session?> ReadAsync(Guid account)
    {
        await using var data = _database.Open();
        return await data.Sessions.AsNoTracking().SingleOrDefaultAsync(one => one.AccountId == account, Cancel);
    }

    /// <summary>Returns the text of the answer, or the code of the error.</summary>
    private static async Task<string> GetAsync(WebApplicationFactory<Program> app, string path, string? cookie)
    {
        using var client = app.ConnectFrom("127.0.0.1");
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"/api/v1/{path}", UriKind.Relative));
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        using var response = await client.SendAsync(request, Cancel);
        Assert.Equal(path != "public", response.Headers.CacheControl?.NoStore ?? false);
        var text = await response.Content.ReadAsStringAsync(Cancel);
        return response.StatusCode == HttpStatusCode.OK
            ? text
            : JsonElement.Parse(text).GetProperty("code").GetString()!;
    }

    private Task<string> GetPrivateAsync(string key) => GetAsync(_app, "private", $"session={key}");

    [Fact]
    public async Task TheKeyOfASessionGivesItsAccountAndOnlyItsHashIsStored()
    {
        var (key, account) = await StartAsync();
        var (otherKey, other) = await StartAsync();

        Assert.Equal(account.ToString(), await GetPrivateAsync(key));
        Assert.Equal(other.ToString(), await GetPrivateAsync(otherKey));

        Assert.NotEqual(key, otherKey);
        // 32 bytes in base64url.
        Assert.Matches("^[A-Za-z0-9_-]{43}$", key);
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(key)), (await ReadAsync(account))!.KeyHash);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASessionEndsAfterExactlyItsTimeWithoutActivity(bool stayLoggedIn)
    {
        var idle = IdleTimeOf(stayLoggedIn);
        var (key, account) = await StartAsync(stayLoggedIn);

        _clock.Advance(idle - Moment);
        Assert.Equal(account.ToString(), await GetPrivateAsync(key));

        _clock.Advance(idle);
        // Being refused is no activity, so it stays ended.
        Assert.Equal("not_logged_in", await GetPrivateAsync(key));
        Assert.Equal("not_logged_in", await GetPrivateAsync(key));
    }

    [Fact]
    public async Task ActivityIsWrittenOnlyWhenItIsMoreThanAMinuteOld()
    {
        var (key, account) = await StartAsync();
        var start = _clock.GetUtcNow();

        _clock.Advance(Minute);
        await GetPrivateAsync(key);
        Assert.Equal(start, (await ReadAsync(account))!.LastActivityAt);

        _clock.Advance(Moment);
        await GetPrivateAsync(key);
        var session = (await ReadAsync(account))!;
        Assert.Equal((start, start + Minute + Moment), (session.StartedAt, session.LastActivityAt));
    }

    [Fact]
    public async Task APublicEndpointIsNoActivityAndWorksWithAnEndedSession()
    {
        var (key, account) = await StartAsync();
        var start = _clock.GetUtcNow();
        _clock.Advance(TimeSpan.FromHours(23));

        Assert.Equal("public", await GetAsync(_app, "public", $"session={key}"));
        Assert.Equal(start, (await ReadAsync(account))!.LastActivityAt);

        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal("public", await GetAsync(_app, "public", $"session={key}"));
        Assert.Equal("not_logged_in", await GetPrivateAsync(key));
    }

    [Theory]
    [InlineData("http://localhost", "session", "__Host-session")]
    [InlineData("https://web.test", "__Host-session", "session")]
    public async Task OnlyTheCookieOfTheWebAddressCounts(string webUrl, string name, string otherName)
    {
        await using var app = _api.WithEndpoints(MapEndpoints, _clock, ("WEB_URL", webUrl));
        var (key, account) = await StartAsync();

        Assert.Equal(account.ToString(), await GetAsync(app, "private", $"{name}={key}"));
        Assert.Equal("not_logged_in", await GetAsync(app, "private", $"{otherName}={key}"));
        // Another website under the same domain can set one with this name in some browsers.
        Assert.Equal("not_logged_in", await GetAsync(app, "private", $"{name.ToUpperInvariant()}={key}"));
    }

    [Fact]
    public async Task AKeyInAnyOtherFormIsNoSession()
    {
        var (key, account) = await StartAsync();
        string[] others =
        [
            "", " ", "%", "%00", "\"", "ä", key[..^1], key + "=", key + "A", key[1..] + key[0], $"\"{key}\"",
            $"%{(int)key[0]:X2}{key[1..]}", key.ToUpperInvariant(), key.ToLowerInvariant(), new('A', 43), new('ä', 43),
            // The last letter holds 4 bits of the key and 2 that a decoder would ignore.
            .. "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_".Where(last => last != key[^1]).Select(last => key[..^1] + last),
            Convert.ToHexString((await ReadAsync(account))!.KeyHash),
        ];

        foreach (var other in others)
        {
            Assert.Equal("not_logged_in", await GetPrivateAsync(other));
        }

        Assert.Equal("not_logged_in", await GetAsync(_app, "private", null));
        Assert.Equal(account.ToString(), await GetPrivateAsync(key));
    }

    // The browser sends those of everything else that runs on the same address too.
    [Theory]
    [InlineData("flag; {0}")]
    [InlineData("{0}; flag")]
    [InlineData("one=a b; {0}")]
    [InlineData("one=[\"a\",1]; {0}")]
    [InlineData("one=ä; {0}")]
    [InlineData("=x; {0};;")]
    public async Task OtherCookiesDoNotHideTheSession(string cookies)
    {
        var (key, account) = await StartAsync();

        Assert.Equal(account.ToString(), await GetAsync(_app, "private", cookies.Replace("{0}", $"session={key}", StringComparison.Ordinal)));
    }

    // Ending a session

    [Fact]
    public async Task EndingASessionGivesItsAccountOnceAndLeavesTheOthers()
    {
        var (key, account) = await StartAsync();
        var (otherKey, other) = await StartAsync();

        // As after two clicks on "Log out".
        var ended = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => EndAsync(key)));

        Assert.Equal(account, Assert.Single(ended, one => one is not null));
        Assert.Equal("not_logged_in", await GetPrivateAsync(key));
        Assert.Equal(other.ToString(), await GetPrivateAsync(otherKey));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("made-up-key")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task EndingNoSessionChangesNothing(string? key) => Assert.Null(await EndAsync(key));

    private async Task<Guid?> EndAsync(string? key)
    {
        await using var data = _database.Open();
        return await new TestSessions(_clock).In(data).EndAsync(key);
    }

    // Replacing

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplacingAllSessionsLeavesANewOneWithTheSameChoice(bool stayLoggedIn)
    {
        var (key, account) = await StartAsync(stayLoggedIn);
        var otherKey = await AddAsync(account, !stayLoggedIn);
        var (strangersKey, stranger) = await StartAsync();
        _clock.Advance(TimeSpan.FromHours(1));

        var (newKey, stays) = (await ReplaceAllAsync(account, key))!.Value;

        Assert.Equal(stayLoggedIn, stays);
        Assert.Equal("not_logged_in", await GetPrivateAsync(key));
        Assert.Equal("not_logged_in", await GetPrivateAsync(otherKey));
        Assert.Equal(account.ToString(), await GetPrivateAsync(newKey));
        Assert.Equal(stranger.ToString(), await GetPrivateAsync(strangersKey));
        var session = (await ReadAsync(account))!;
        Assert.Equal(
            (stayLoggedIn, _clock.GetUtcNow(), _clock.GetUtcNow()),
            (session.StayLoggedIn, session.StartedAt, session.LastActivityAt));
    }

    [Fact]
    public async Task WithoutItsOwnSessionAnAccountKeepsTheOthers()
    {
        var (key, account) = await StartAsync();
        var (strangersKey, stranger) = await StartAsync();

        Assert.Null(await ReplaceAllAsync(account, null));
        Assert.Null(await ReplaceAllAsync(account, new string('A', 43)));
        Assert.Null(await ReplaceAllAsync(account, strangersKey));

        Assert.Equal(account.ToString(), await GetPrivateAsync(key));
        Assert.Equal(stranger.ToString(), await GetPrivateAsync(strangersKey));
    }

    private async Task<string> AddAsync(Guid account, bool stayLoggedIn)
    {
        await using var data = _database.Open();
        var key = new TestSessions(_clock).Add(data, account, stayLoggedIn);
        await data.SaveChangesAsync(Cancel);
        return key;
    }

    private async Task<(string Key, bool StayLoggedIn)?> ReplaceAllAsync(Guid account, string? key)
    {
        await using var data = _database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        var session = await new TestSessions(_clock).In(data).ReplaceAllAsync(account, key);
        await data.SaveChangesAsync(Cancel);
        await transaction.CommitAsync(Cancel);
        return session;
    }

    // At the same moment

    [Fact]
    public async Task ManyRequestsAtTheSameMomentAllWork()
    {
        var (key, account) = await StartAsync();
        _clock.Advance(TimeSpan.FromHours(1));

        var answers = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => GetPrivateAsync(key)));

        Assert.All(answers, answer => Assert.Equal(account.ToString(), answer));
        Assert.Equal(_clock.GetUtcNow(), (await ReadAsync(account))!.LastActivityAt);
    }

    [Fact]
    public async Task ARequestDoesNotBringBackASessionThatIsDeletedMeanwhile()
    {
        var (key, account) = await StartAsync();
        _clock.Advance(TimeSpan.FromHours(1));
        await using var data = _database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.Sessions.Where(one => one.AccountId == account).ExecuteDeleteAsync(Cancel);

        var request = GetPrivateAsync(key);
        while (!await _database.OneWaitsAsync())
        {
            Assert.False(request.IsCompleted, "The request did not write its activity");
            await Task.Delay(20, Cancel);
        }

        await transaction.CommitAsync(Cancel);
        // It came before the end of the session.
        Assert.Equal(account.ToString(), await request);
        Assert.Null(await ReadAsync(account));
        Assert.Equal("not_logged_in", await GetPrivateAsync(key));
    }
}
