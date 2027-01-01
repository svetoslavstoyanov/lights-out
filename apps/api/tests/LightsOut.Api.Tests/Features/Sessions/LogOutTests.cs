using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace LightsOut.Api.Tests.Features.Sessions;

/// <summary>What the acceptance tests of logOut do not show.</summary>
[Trait("Needs", "Docker")]
public sealed class LogOutTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private readonly StoppedClock _clock = new();
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public LogOutTests(TestDatabase database)
    {
        _database = database;
        _api = new TestApi(database.Port);
        _app = _api.WithEndpoints(_ => { }, _clock);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
    }

    /// <summary>A new session of a new account.</summary>
    private async Task<(string Key, Account Account)> StartAsync()
    {
        var account = TestDatabase.NewAccount();
        account.Id = Guid.NewGuid();
        await using var data = _database.Open();
        data.Users.Add(account);
        var key = new TestSessions(_clock).Add(data, account.Id, stayLoggedIn: false);
        await data.SaveChangesAsync(Cancel);
        return (key, account);
    }

    private async Task<HttpResponseMessage> LogOutAsync(string key)
    {
        using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var request = new HttpRequestMessage(HttpMethod.Delete, new Uri("/api/v1/sessions/current", UriKind.Relative));
        request.Headers.Add("Cookie", $"session={key}");
        return await client.SendAsync(request, Cancel);
    }

    private static void AssertLoggedOut(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var cookie = SetCookieHeaderValue.Parse(Assert.Single(response.Headers.GetValues("Set-Cookie")));
        Assert.Equal(("session", ""), (cookie.Name.Value, cookie.Value.Value));
    }

    private async Task<int> RecordsAsync(Account account)
    {
        await using var data = _database.Open();
        return await data.SecurityRecords.CountAsync(
            one => one.AccountId == account.Id && one.Type == SecurityRecordType.LoggedOut, Cancel);
    }

    [Fact]
    public async Task ASessionThatAnotherRequestEndsMeanwhileIsLoggedOutWithoutARecord()
    {
        var (key, account) = await StartAsync();
        // So that the request writes its activity, for which it waits after it found the session.
        _clock.Advance(TimeSpan.FromHours(1));
        await using var data = _database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.Sessions.Where(one => one.AccountId == account.Id).ExecuteDeleteAsync(Cancel);

        var answer = LogOutAsync(key);
        while (!await _database.OneWaitsAsync())
        {
            Assert.False(answer.IsCompleted, "The request did not write its activity");
            await Task.Delay(20, Cancel);
        }

        await transaction.CommitAsync(Cancel);

        using var response = await answer;
        AssertLoggedOut(response);
        Assert.Equal(0, await RecordsAsync(account));
    }

    [Fact]
    public async Task ALogoutWaitsForTheDeletionOfItsAccountAndThenSucceedsWithoutARecord()
    {
        var (key, account) = await StartAsync();
        await using var data = _database.Open();
        // Of all accounts, because a deletion empties the account of its records.
        var records = await data.SecurityRecords.CountAsync(one => one.Type == SecurityRecordType.LoggedOut, Cancel);
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.LockAccountByIdAsync(account.Id, Cancel);

        var answer = LogOutAsync(key);
        while (!await _database.OneWaitsAsync())
        {
            Assert.False(answer.IsCompleted, "The logout did not wait for the account");
            await Task.Delay(20, Cancel);
        }

        // Deletes the session too. If the logout had deleted it before it waits, this would be a deadlock.
        await data.Users.Where(one => one.Id == account.Id).ExecuteDeleteAsync(Cancel);
        await transaction.CommitAsync(Cancel);

        using var response = await answer;
        AssertLoggedOut(response);
        Assert.Equal(records, await data.SecurityRecords.CountAsync(one => one.Type == SecurityRecordType.LoggedOut, Cancel));
    }

    [Fact]
    public async Task ASessionStaysWhenItsEndCannotBeRecorded()
    {
        var (key, account) = await StartAsync();
        await using var data = _database.Open();
        await data.Database.ExecuteSqlAsync(
            $"""ALTER TABLE "SecurityRecords" ADD CONSTRAINT "Refused" CHECK ("Type" <> 'loggedOut') NOT VALID""", Cancel);
        try
        {
            using var response = await LogOutAsync(key);

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.False(response.Headers.Contains("Set-Cookie"));
            var error = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
            Assert.Equal("internal_error", error.GetProperty("code").GetString());
        }
        finally
        {
            await data.Database.ExecuteSqlAsync($"""ALTER TABLE "SecurityRecords" DROP CONSTRAINT "Refused" """, Cancel);
        }

        // So the player can try again.
        using var again = await LogOutAsync(key);
        AssertLoggedOut(again);
        Assert.Equal(1, await RecordsAsync(account));
    }
}
