using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using LightsOut.Api.Tests.Features.Sessions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>
/// What the acceptance tests of resetPassword do not show: when the new password is hashed, and what
/// happens meanwhile. The emails with links are in AccountEmailsTests.
/// </summary>
[Trait("Needs", "Docker")]
public sealed class PasswordResetTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private const string OldPassword = "violet kettle orbit 9";
    private const string NewPassword = "copper lantern river 4";

    private readonly StoppedClock _clock = new();
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public PasswordResetTests(TestDatabase database)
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

    /// <summary>A confirmed account with one session, one failed login and a reset link.</summary>
    private async Task<(Account Account, string Token)> SaveAsync()
    {
        var account = TestDatabase.NewAccount();
        account.EmailConfirmed = true;
        account.PasswordHash = await new Argon2idHasher(new SemaphoreSlim(1)).HashAsync(OldPassword);
        await using var data = _database.Open();
        data.Users.Add(account);
        new TestSessions(_clock).Add(data, account.Id, stayLoggedIn: false);
        data.LoginAttempts.Add(new LoginAttempts { EmailHash = HashOf(account), Attempts = [_clock.GetUtcNow()] });
        await data.SaveChangesAsync(Cancel);
        var link = await TestLinks.In(data, _clock).AddAsync(account.Id, EmailLinkPurpose.ResetPassword, Cancel);
        return (account, link.Token);
    }

    private static byte[] HashOf(Account account) => SHA256.HashData(Encoding.UTF8.GetBytes(account.NormalizedEmail!));

    /// <summary>The result is "done" or the code of the error.</summary>
    private static async Task<string> ResetAsync(WebApplicationFactory<Program> app, string token)
    {
        using var client = app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/password-resets", UriKind.Relative), new { token, password = NewPassword }, Cancel);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return response.IsSuccessStatusCode
            ? "done"
            : (await response.Content.ReadFromJsonAsync<JsonElement>(Cancel)).GetProperty("code").GetString()!;
    }

    /// <summary>What a reset changes, in one text.</summary>
    private async Task<string> StateAsync(Account account)
    {
        var hash = HashOf(account);
        await using var data = _database.Open();
        var stored = await data.Users.AsNoTracking().SingleOrDefaultAsync(one => one.Id == account.Id, Cancel);
        return string.Join(
            ", ",
            stored?.PasswordHash == account.PasswordHash ? "old password" : "new password",
            $"{await data.Sessions.CountAsync(one => one.AccountId == account.Id, Cancel)} sessions",
            $"{await data.LoginAttempts.CountAsync(one => one.EmailHash == hash, Cancel)} attempts",
            $"{await data.SecurityRecords.CountAsync(one => one.AccountId == account.Id && one.Type == SecurityRecordType.PasswordReset, Cancel)} resets");
    }

    private WebApplicationFactory<Program> WithPlaces(SemaphoreSlim places) =>
        _app.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton(new Argon2idHasher(places))));

    [Fact]
    public async Task ALinkThatDoesNotWorkCostsNoHash()
    {
        using var places = new SemaphoreSlim(0);
        await using var app = WithPlaces(places);

        Assert.Equal("link_unknown", await ResetAsync(app, new string('a', 64)).WaitAsync(TimeSpan.FromSeconds(20), Cancel));
    }

    [Fact]
    public async Task ALinkThatIsUsedDuringTheHashingChangesNothing()
    {
        var (account, token) = await SaveAsync();
        using var places = new SemaphoreSlim(0);
        await using var app = WithPlaces(places);
        var reset = ResetAsync(app, token);
        // Long enough to reach the hashing, where it stays. An open transaction would keep its locks
        // and one of the few connections.
        await Task.Delay(1500, Cancel);
        Assert.False(reset.IsCompleted);
        await using var data = _database.Open();
        Assert.Equal(0, await data.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM pg_stat_activity WHERE state LIKE 'idle in transaction%'
            """).SingleAsync(Cancel));

        await data.EmailLinks.Where(link => link.AccountId == account.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(link => link.UsedAt, _clock.GetUtcNow()), Cancel);
        places.Release();

        Assert.Equal("link_used", await reset);
        Assert.Equal("old password, 1 sessions, 1 attempts, 0 resets", await StateAsync(account));
    }
}
