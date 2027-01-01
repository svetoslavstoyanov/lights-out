using System.Net;
using System.Text.Json;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Tests.Common;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Tests.Features.Sessions;

/// <summary>What the acceptance tests of sessions do not show.</summary>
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
        _app = _api.WithControllers().WithEndpoints(_ => { }, _clock);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
    }

    /// <summary>A new session of a new account.</summary>
    private async Task<(string Key, Guid Account)> StartAsync()
    {
        var account = TestDatabase.NewAccount();
        account.Id = Guid.NewGuid();
        await using var data = _database.Open();
        data.Users.Add(account);
        var key = new TestSessions(_clock).Add(data, account.Id, stayLoggedIn: false);
        await data.SaveChangesAsync(Cancel);
        return (key, account.Id);
    }

    private async Task<Session?> ReadAsync(Guid account)
    {
        await using var data = _database.Open();
        return await data.Sessions.AsNoTracking().SingleOrDefaultAsync(one => one.AccountId == account, Cancel);
    }

    /// <summary>Returns the text of the answer, or the code of the error.</summary>
    private static async Task<string> GetAsync(WebApplicationFactory<Program> app, string cookie)
    {
        using var client = app.ConnectFrom("127.0.0.1");
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/test/account", UriKind.Relative));
        request.Headers.Add("Cookie", cookie);

        using var response = await client.SendAsync(request, Cancel);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var text = await response.Content.ReadAsStringAsync(Cancel);
        return response.StatusCode == HttpStatusCode.OK
            ? text
            : JsonElement.Parse(text).GetProperty("code").GetString()!;
    }

    private Task<string> GetPrivateAsync(string key) => GetAsync(_app, $"session={key}");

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
    public async Task OverHttpsOnlyTheExactNameOfTheCookieCounts()
    {
        await using var app = _api.WithControllers().WithEndpoints(_ => { }, _clock, ("WEB_URL", "https://web.test"));
        var (key, account) = await StartAsync();

        Assert.Equal(account.ToString(), await GetAsync(app, $"__Host-session={key}"));
        // Another website under the same domain can set these in some browsers.
        Assert.Equal("not_logged_in", await GetAsync(app, $"session={key}"));
        Assert.Equal("not_logged_in", await GetAsync(app, $"__HOST-SESSION={key}"));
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
