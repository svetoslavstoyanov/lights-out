using LightsOut.Api.Tests.Features.Sessions;
using System.Net.Http.Json;
using System.Net;
using System.Text.Json;
using LightsOut.Api.Features.Sessions.Services;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Tests.Accounts;

/// <summary>What the acceptance tests of getAccount do not show.</summary>
[Trait("Needs", "Docker")]
public sealed class GetAccountTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private readonly StoppedClock _clock = new();
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public GetAccountTests(TestDatabase database)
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

    [Fact]
    public async Task AnAccountThatIsDeletedDuringTheRequestIsNotLoggedIn()
    {
        var account = TestDatabase.NewAccount();
        account.Id = Guid.NewGuid();
        await using var data = _database.Open();
        data.Users.Add(account);
        var key = new TestSessions(_clock).Add(data, account.Id, stayLoggedIn: false);
        await data.SaveChangesAsync(Cancel);
        // So that the request writes its activity, for which it waits after it found the session.
        _clock.Advance(TimeSpan.FromHours(1));
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.Users.Where(one => one.Id == account.Id).ExecuteDeleteAsync(Cancel);
        using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/account", UriKind.Relative));
        request.Headers.Add("Cookie", $"session={key}");

        var answer = client.SendAsync(request, Cancel);
        while (!await _database.OneWaitsAsync())
        {
            Assert.False(answer.IsCompleted, "The request did not write its activity");
            await Task.Delay(20, Cancel);
        }

        await transaction.CommitAsync(Cancel);

        using var response = await answer;
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal("not_logged_in", error.GetProperty("code").GetString());
    }
}
