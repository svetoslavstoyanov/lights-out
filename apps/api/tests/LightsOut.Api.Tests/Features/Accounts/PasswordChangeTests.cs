using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using LightsOut.Api.Tests.Features.Sessions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>
/// What the acceptance tests of changePassword do not show: what happens at the same moment, in both
/// orders. The password check itself is in CurrentPasswordTests.
/// </summary>
[Trait("Needs", "Docker")]
public sealed class PasswordChangeTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private const string Password = "violet kettle orbit 9";
    private const string NewPassword = "copper lantern river 4";
    private const string ResetPassword = "marble window forest 7";

    private readonly StoppedClock _clock = new();
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public PasswordChangeTests(TestDatabase database)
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

    private sealed record Player(Account Account, string Key, string Token);

    /// <summary>A confirmed account with two sessions, a failed login and a reset link.</summary>
    private async Task<Player> SaveAsync()
    {
        var account = TestDatabase.NewAccount();
        account.EmailConfirmed = true;
        account.PasswordHash = await new Argon2idHasher(new SemaphoreSlim(1)).HashAsync(Password);
        await using var data = _database.Open();
        data.Users.Add(account);
        var sessions = new TestSessions(_clock);
        var key = sessions.Add(data, account.Id, stayLoggedIn: false);
        sessions.Add(data, account.Id, stayLoggedIn: true);
        data.LoginAttempts.Add(new LoginAttempts { EmailHash = HashOf(account), Attempts = [_clock.GetUtcNow()] });
        await data.SaveChangesAsync(Cancel);
        var link = await TestLinks.In(data, _clock).AddAsync(account.Id, EmailLinkPurpose.ResetPassword, Cancel);
        return new(account, key, link.Token);
    }

    private static byte[] HashOf(Account account) => SHA256.HashData(Encoding.UTF8.GetBytes(account.NormalizedEmail!));

    /// <summary>The result is "done" or the code of the error, which never touches the cookie.</summary>
    private async Task<string> SendAsync(HttpMethod method, string path, object? body = null, string? key = null)
    {
        using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Content = body is null ? null : JsonContent.Create(body);
        if (key is not null)
        {
            request.Headers.Add("Cookie", $"session={key}");
        }

        using var response = await client.SendAsync(request, Cancel);
        Assert.True(response.Headers.CacheControl?.NoStore);
        if (response.IsSuccessStatusCode)
        {
            return "done";
        }

        Assert.False(response.Headers.Contains("Set-Cookie"));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Cancel)).GetProperty("code").GetString()!;
    }

    /// <summary>Waits until this many queries wait for another transaction.</summary>
    private async Task UntilWaitingAsync(int number)
    {
        await using var data = _database.Open();
        for (var time = 0; await data.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM pg_stat_activity WHERE wait_event_type = 'Lock'
            """).SingleAsync(Cancel) != number; time++)
        {
            Assert.True(time < 500, $"There were never {number} queries that wait");
            await Task.Delay(20, Cancel);
        }
    }

    /// <summary>What a change changes, in one text.</summary>
    private async Task<string> StateAsync(Account account)
    {
        var (id, hash) = (account.Id, HashOf(account));
        await using var data = _database.Open();
        var stored = await data.Users.AsNoTracking().SingleAsync(one => one.Id == id, Cancel);
        var attempts = await data.LoginAttempts.AsNoTracking().SingleOrDefaultAsync(one => one.EmailHash == hash, Cancel);
        return string.Join(
            ", ",
            stored.PasswordHash == account.PasswordHash ? "old hash" : "new hash",
            $"{await data.Sessions.CountAsync(one => one.AccountId == id, Cancel)} sessions",
            $"{await data.EmailLinks.CountAsync(one => one.AccountId == id && one.UsedAt == null, Cancel)} open links",
            $"{attempts?.Attempts.Count ?? 0} attempts",
            $"{await data.SecurityRecords.CountAsync(one => one.AccountId == id && one.Type == SecurityRecordType.PasswordChanged, Cancel)} changes");
    }

    private const string Changed = "new hash, 1 sessions, 0 open links, 0 attempts, 1 changes";

    /// <summary>
    /// Both have checked what they can and wait for the account, one behind the other. PostgreSQL gives
    /// it to them in this order.
    /// </summary>
    [Theory]
    [InlineData("change", "log in", "invalid_credentials", Changed)]
    [InlineData("change", "reset", "link_used", Changed)]
    [InlineData("log out", "change", "not_logged_in", "old hash, 1 sessions, 1 open links, 2 attempts, 0 changes")]
    [InlineData("log in", "change", "done", Changed)]
    [InlineData("reset", "change", "wrong_password", "new hash, 0 sessions, 0 open links, 0 attempts, 0 changes")]
    public async Task OfTwoAtTheSameMomentTheSecondSeesWhatTheFirstDid(string first, string second, string answer, string state)
    {
        var player = await SaveAsync();
        await using var other = _database.Open();
        await using var transaction = await other.Database.BeginTransactionAsync(Cancel);
        await other.LockAccountByIdAsync(player.Account.Id, Cancel);

        var one = StartAsync(first);
        await UntilWaitingAsync(1);
        var two = StartAsync(second);
        await UntilWaitingAsync(2);
        await transaction.RollbackAsync(Cancel);

        Assert.Equal(("done", answer), (await one, await two));
        Assert.Equal(state, await StateAsync(player.Account));

        Task<string> StartAsync(string action) => action switch
        {
            "change" => SendAsync(
                HttpMethod.Post,
                "/api/v1/password-changes",
                new { currentPassword = Password, newPassword = NewPassword },
                player.Key),
            "log in" => SendAsync(
                HttpMethod.Post,
                "/api/v1/sessions",
                new { email = player.Account.Email, password = Password, stayLoggedIn = false }),
            "log out" => SendAsync(HttpMethod.Delete, "/api/v1/sessions/current", key: player.Key),
            "reset" => SendAsync(
                HttpMethod.Post, "/api/v1/password-resets", new { token = player.Token, password = ResetPassword }),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };
    }
}
