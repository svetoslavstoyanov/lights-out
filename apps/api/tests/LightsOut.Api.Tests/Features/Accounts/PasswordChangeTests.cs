using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Services;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Tests.Common.Email;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using LightsOut.Api.Tests.Features.Sessions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>
/// What the acceptance tests of changePassword do not show: what is locked and when, what happens at the
/// same moment, in both orders, and what is left after a failure. The password check itself is in
/// CurrentPasswordTests.
/// </summary>
[Trait("Needs", "Docker")]
public sealed class PasswordChangeTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private const string Password = "violet kettle orbit 9";
    private const string NewPassword = "copper lantern river 4";
    private const string ResetPassword = "marble window forest 7";

    private readonly StoppedClock _clock = new();
    private readonly TestMailServer _server = new();
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public PasswordChangeTests(TestDatabase database)
    {
        _database = database;
        _api = new TestApi(database.Port);
        _app = _api.WithEndpoints(
            _ => { }, _clock, ("SMTP_URL", $"smtp://127.0.0.1:{_server.Port}"), ("WEB_URL", "http://web.test"));
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
        await _server.DisposeAsync();
    }

    private sealed record Player(Account Account, string Key, string OtherKey, string Token);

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
        var otherKey = sessions.Add(data, account.Id, stayLoggedIn: true);
        data.LoginAttempts.Add(new LoginAttempts { EmailHash = HashOf(account), Attempts = [_clock.GetUtcNow()] });
        await data.SaveChangesAsync(Cancel);
        var link = await new EmailLinks(_clock).AddAsync(data, account.Id, EmailLinkPurpose.ResetPassword, Cancel);
        return new(account, key, otherKey, link.Token);
    }

    private static byte[] HashOf(Account account) => SHA256.HashData(Encoding.UTF8.GetBytes(account.NormalizedEmail!));

    /// <summary>The result is "done" or the code of the error, which never touches the cookie.</summary>
    private static async Task<string> SendAsync(
        WebApplicationFactory<Program> app,
        HttpMethod method,
        string path,
        object? body = null,
        string? key = null,
        CancellationTokenSource? browser = null)
    {
        using var client = app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Content = body is null ? null : JsonContent.Create(body);
        if (key is not null)
        {
            request.Headers.Add("Cookie", $"session={key}");
        }

        using var response = await client.SendAsync(request, browser?.Token ?? Cancel);
        Assert.True(response.Headers.CacheControl?.NoStore);
        if (response.IsSuccessStatusCode)
        {
            return "done";
        }

        Assert.False(response.Headers.Contains("Set-Cookie"));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Cancel)).GetProperty("code").GetString()!;
    }

    private static Task<string> ChangeAsync(
        WebApplicationFactory<Program> app, string key, CancellationTokenSource? browser = null) =>
        SendAsync(
            app,
            HttpMethod.Post,
            "/api/v1/password-changes",
            new { currentPassword = Password, newPassword = NewPassword },
            key,
            browser);

    private Task<string> LogInAsync(Account account, string password) => SendAsync(
        _app, HttpMethod.Post, "/api/v1/sessions", new { email = account.Email, password, stayLoggedIn = false });

    private Task<string> ResetAsync(string token, string password) =>
        SendAsync(_app, HttpMethod.Post, "/api/v1/password-resets", new { token, password });

    private async Task DoAsync(Func<AppDbContext, Task> change)
    {
        await using var data = _database.Open();
        await change(data);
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
        var stored = await data.Users.AsNoTracking().SingleOrDefaultAsync(one => one.Id == id, Cancel);
        var attempts = await data.LoginAttempts.AsNoTracking().SingleOrDefaultAsync(one => one.EmailHash == hash, Cancel);
        return string.Join(
            ", ",
            stored is null ? "no account" : stored.PasswordHash == account.PasswordHash ? "old hash" : "new hash",
            $"{await data.Sessions.CountAsync(one => one.AccountId == id, Cancel)} sessions",
            $"{await data.EmailLinks.CountAsync(one => one.AccountId == id && one.UsedAt == null, Cancel)} open links",
            $"{attempts?.Attempts.Count ?? 0} attempts",
            $"{await data.SecurityRecords.CountAsync(one => one.AccountId == id && one.Type == SecurityRecordType.PasswordChanged, Cancel)} changes");
    }

    private const string Unchanged = "old hash, 2 sessions, 1 open links, 1 attempts, 0 changes";
    private const string Changed = "new hash, 1 sessions, 0 open links, 0 attempts, 1 changes";

    /// <summary>The number of notices, once everything that waited is sent.</summary>
    private async Task<int> NoticesAsync()
    {
        await _app.DisposeAsync();
        return _server.Accepted.Count(one => one.Raw.Contains("Subject: Your password was changed", StringComparison.Ordinal));
    }

    // One change

    [Fact]
    public async Task AChangeSendsOneNoticeAndLogsNoSecret()
    {
        var player = await SaveAsync();
        Assert.Equal(Unchanged, await StateAsync(player.Account));

        Assert.Equal("done", await ChangeAsync(_app, player.Key));

        Assert.Equal(Changed, await StateAsync(player.Account));
        Assert.Equal("invalid_credentials", await LogInAsync(player.Account, Password));
        Assert.Equal("done", await LogInAsync(player.Account, NewPassword));
        Assert.Equal(1, await NoticesAsync());
        Assert.NotEmpty(_api.Logs.Lines);
        Assert.All(_api.Logs.Lines, line => Assert.All([Password, NewPassword, player.Key, player.Account.Email!], secret =>
            Assert.DoesNotContain(secret, line, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task AnErrorInTheLastStepChangesNothingAndSendsNothing()
    {
        var player = await SaveAsync();
        // It fails at the very end, when everything is written and only the commit is left.
        await DoAsync(data => data.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION refuse() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE 'refused'; END $$;
            CREATE CONSTRAINT TRIGGER refuse AFTER INSERT ON "SecurityRecords"
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION refuse()
            """, Cancel));
        try
        {
            Assert.Equal("internal_error", await ChangeAsync(_app, player.Key));
        }
        finally
        {
            await DoAsync(data => data.Database.ExecuteSqlRawAsync("DROP FUNCTION refuse() CASCADE", Cancel));
        }

        // Only the attempt of this change was counted.
        Assert.Equal(Unchanged.Replace("1 attempts", "2 attempts", StringComparison.Ordinal), await StateAsync(player.Account));
        Assert.Equal(0, await NoticesAsync());
    }

    [Fact]
    public async Task AChangeGoesOnWhenTheBrowserHangsUp()
    {
        var player = await SaveAsync();
        using var browser = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        await using var other = _database.Open();
        await using var transaction = await other.Database.BeginTransactionAsync(Cancel);
        await other.LockAccountByIdAsync(player.Account.Id, Cancel);

        var change = ChangeAsync(_app, player.Key, browser);
        await UntilWaitingAsync(1);
        await browser.CancelAsync();
        // Long enough to stop the query, if it listened.
        await Task.Delay(300, Cancel);
        await UntilWaitingAsync(1);
        await transaction.RollbackAsync(Cancel);

        // The test server ends the request of a browser that is gone only when the endpoint has ended.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => change);
        Assert.Equal(Changed, await StateAsync(player.Account));
        Assert.Equal(1, await NoticesAsync());
    }

    // At the same moment

    [Fact]
    public async Task AChangeLocksTheAccountBeforeAnythingElseAndHashesNothingAfterwards()
    {
        var player = await SaveAsync();
        var (id, hash) = (player.Account.Id, HashOf(player.Account));
        using var places = new SemaphoreSlim(1);
        await using var app = _app.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton(new Argon2idHasher(places))));
        await using var other = _database.Open();
        await using var transaction = await other.Database.BeginTransactionAsync(Cancel);
        await other.LockAccountByIdAsync(id, Cancel);

        var change = ChangeAsync(app, player.Key);
        await UntilWaitingAsync(1);

        // Fails at once if the change has one of them already.
        await other.Database.ExecuteSqlAsync($"""SELECT * FROM "EmailLinks" WHERE "AccountId" = {id} FOR UPDATE NOWAIT""", Cancel);
        await other.Database.ExecuteSqlAsync($"""SELECT * FROM "Sessions" WHERE "AccountId" = {id} FOR UPDATE NOWAIT""", Cancel);
        await other.Database.ExecuteSqlAsync($"""SELECT * FROM "LoginAttempts" WHERE "EmailHash" = {hash} FOR UPDATE NOWAIT""", Cancel);
        // From here on, a hash would wait forever.
        await places.WaitAsync(Cancel);
        await transaction.CommitAsync(Cancel);
        Assert.Equal("done", await change.WaitAsync(TimeSpan.FromSeconds(20), Cancel));
        Assert.Equal(Changed, await StateAsync(player.Account));
    }

    /// <summary>
    /// Both have checked what they can and wait for the account, one behind the other. PostgreSQL gives
    /// it to them in this order.
    /// </summary>
    [Theory]
    [InlineData("change", "log out", "done", "done", Changed, 1)]
    [InlineData("change", "log in", "done", "invalid_credentials", "new hash, 1 sessions, 0 open links, 0 attempts, 1 changes", 1)]
    [InlineData("change", "reset", "done", "link_used", Changed, 1)]
    [InlineData("change", "delete", "done", "wrong_password", Changed, 1)]
    [InlineData("change", "change elsewhere", "done", "wrong_password", Changed, 1)]
    [InlineData("log out", "change", "done", "not_logged_in", "old hash, 1 sessions, 1 open links, 2 attempts, 0 changes", 0)]
    [InlineData("log out elsewhere", "change", "done", "done", Changed, 1)]
    [InlineData("log in", "change", "done", "done", Changed, 1)]
    [InlineData("reset", "change", "done", "wrong_password", "new hash, 0 sessions, 0 open links, 0 attempts, 0 changes", 1)]
    // The password is right, but the session has ended.
    [InlineData("reset to the same", "change", "done", "not_logged_in", "new hash, 0 sessions, 0 open links, 0 attempts, 0 changes", 1)]
    [InlineData("delete", "change", "done", "not_logged_in", "no account, 0 sessions, 0 open links, 0 attempts, 0 changes", 0)]
    public async Task OfTwoAtTheSameMomentTheSecondSeesWhatTheFirstDid(
        string first, string second, string firstAnswer, string secondAnswer, string state, int notices)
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

        Assert.Equal((firstAnswer, secondAnswer), (await one, await two));
        Assert.Equal(state, await StateAsync(player.Account));
        Assert.Equal(notices, await NoticesAsync());

        Task<string> StartAsync(string action) => action switch
        {
            "change" => ChangeAsync(_app, player.Key),
            "change elsewhere" => ChangeAsync(_app, player.OtherKey),
            "log in" => LogInAsync(player.Account, Password),
            "log out" => SendAsync(_app, HttpMethod.Delete, "/api/v1/sessions/current", key: player.Key),
            "log out elsewhere" => SendAsync(_app, HttpMethod.Delete, "/api/v1/sessions/current", key: player.OtherKey),
            "reset" => ResetAsync(player.Token, ResetPassword),
            "reset to the same" => ResetAsync(player.Token, Password),
            "delete" => SendAsync(
                _app, HttpMethod.Post, "/api/v1/account-deletions", new { password = Password }, player.OtherKey),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };
    }
}
