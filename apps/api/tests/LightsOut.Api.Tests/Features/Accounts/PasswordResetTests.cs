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
/// What the acceptance tests of resetPassword do not show: what is locked and when, what happens at the
/// same moment, and what is left after a failure. The emails with links are in AccountEmailsTests.
/// </summary>
[Trait("Needs", "Docker")]
public sealed class PasswordResetTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private const string OldPassword = "violet kettle orbit 9";
    private const string NewPassword = "copper lantern river 4";

    private readonly StoppedClock _clock = new();
    private readonly TestMailServer _server = new();
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public PasswordResetTests(TestDatabase database)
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
        var link = await new EmailLinks(_clock).AddAsync(data, account.Id, EmailLinkPurpose.ResetPassword, Cancel);
        return (account, link.Token);
    }

    private static byte[] HashOf(Account account) => SHA256.HashData(Encoding.UTF8.GetBytes(account.NormalizedEmail!));

    private static async Task<string> SendAsync(WebApplicationFactory<Program> app, string path, object body)
    {
        using var client = app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var response = await client.PostAsJsonAsync(new Uri(path, UriKind.Relative), body, Cancel);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return response.IsSuccessStatusCode
            ? "done"
            : (await response.Content.ReadFromJsonAsync<JsonElement>(Cancel)).GetProperty("code").GetString()!;
    }

    /// <summary>The result is "done" or the code of the error.</summary>
    private static Task<string> ResetAsync(WebApplicationFactory<Program> app, string token) =>
        SendAsync(app, "/api/v1/password-resets", new { token, password = NewPassword });

    private Task<string> LogInAsync(Account account, string password) =>
        SendAsync(_app, "/api/v1/sessions", new { email = account.Email, password, stayLoggedIn = false });

    private Task<string> AskAsync(Account account) =>
        SendAsync(_app, "/api/v1/password-reset-emails", new { email = account.Email });

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        for (var time = 0; !await condition(); time++)
        {
            Assert.True(time < 500, "It did not happen");
            await Task.Delay(20, Cancel);
        }
    }

    /// <summary>Waits until this many queries wait for another transaction.</summary>
    private Task UntilWaitingAsync(int number) => UntilAsync(async () =>
    {
        await using var data = _database.Open();
        return await data.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM pg_stat_activity WHERE wait_event_type = 'Lock'
            """).SingleAsync(Cancel) == number;
    });

    private async Task ChangeAsync(Func<AppDbContext, Task> change)
    {
        await using var data = _database.Open();
        await change(data);
    }

    /// <summary>What a reset changes, in one text: it is the same before and after one that failed.</summary>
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

    private const string Unchanged = "old password, 1 sessions, 1 attempts, 0 resets";
    private const string Changed = "new password, 0 sessions, 0 attempts, 1 resets";

    [Fact]
    public async Task NoLogLineHasTheTokenThePasswordOrTheAddress()
    {
        var (account, token) = await SaveAsync();

        Assert.Equal("done", await ResetAsync(_app, token));
        await UntilAsync(() => Task.FromResult(!_server.Accepted.IsEmpty));

        Assert.Equal(Changed, await StateAsync(account));
        Assert.NotEmpty(_api.Logs.Lines);
        Assert.All(_api.Logs.Lines, line =>
        {
            Assert.DoesNotContain(token, line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(NewPassword, line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(account.Email!, line, StringComparison.OrdinalIgnoreCase);
        });
    }

    // While the password is hashed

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

    [Theory]
    [InlineData("nothing", "done", Changed)]
    [InlineData("used", "link_used", Unchanged)]
    [InlineData("replaced", "link_replaced", Unchanged)]
    [InlineData("expired", "link_expired", Unchanged)]
    [InlineData("deleted", "link_unknown", "new password, 0 sessions, 1 attempts, 0 resets")]
    public async Task ALinkThatStopsWorkingDuringTheHashingChangesNothing(string change, string code, string state)
    {
        var (account, token) = await SaveAsync();
        using var places = new SemaphoreSlim(0);
        await using var app = WithPlaces(places);
        var reset = ResetAsync(app, token);
        // Long enough to reach the hashing, where it stays. An open transaction would keep its locks
        // and one of the few connections.
        await Task.Delay(1500, Cancel);
        Assert.False(reset.IsCompleted);
        await ChangeAsync(async data => Assert.Equal(0, await data.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM pg_stat_activity WHERE state LIKE 'idle in transaction%'
            """).SingleAsync(Cancel)));

        await ChangeAsync(data =>
        {
            var now = _clock.GetUtcNow();
            var links = data.EmailLinks.Where(link => link.AccountId == account.Id);
            switch (change)
            {
                case "used":
                    return links.ExecuteUpdateAsync(set => set.SetProperty(link => link.UsedAt, now), Cancel);
                case "replaced":
                    return links.ExecuteUpdateAsync(set => set.SetProperty(link => link.ReplacedAt, now), Cancel);
                case "expired":
                    _clock.Advance(TimeSpan.FromHours(1));
                    return Task.CompletedTask;
                case "deleted":
                    // With its links and sessions.
                    return data.Users.Where(one => one.Id == account.Id).ExecuteDeleteAsync(Cancel);
                default:
                    return Task.CompletedTask;
            }
        });
        places.Release();

        Assert.Equal(code, await reset);
        Assert.Equal(state, await StateAsync(account));
        await _app.DisposeAsync();
        await app.DisposeAsync();
        Assert.Equal(change == "nothing" ? 1 : 0, _server.Accepted.Count);
    }

    // At the same moment

    [Fact]
    public async Task AResetLocksTheAccountBeforeAnythingElse()
    {
        var (account, token) = await SaveAsync();
        var hash = HashOf(account);
        await using var other = _database.Open();
        await using var transaction = await other.Database.BeginTransactionAsync(Cancel);
        await other.LockAccountAsync(account.NormalizedEmail!, Cancel);

        var reset = ResetAsync(_app, token);
        await UntilWaitingAsync(1);

        // Fails at once if the reset has one of them already.
        await other.Database.ExecuteSqlAsync($"""SELECT * FROM "EmailLinks" WHERE "AccountId" = {account.Id} FOR UPDATE NOWAIT""", Cancel);
        await other.Database.ExecuteSqlAsync($"""SELECT * FROM "Sessions" WHERE "AccountId" = {account.Id} FOR UPDATE NOWAIT""", Cancel);
        await other.Database.ExecuteSqlAsync($"""SELECT * FROM "LoginAttempts" WHERE "EmailHash" = {hash} FOR UPDATE NOWAIT""", Cancel);
        await transaction.CommitAsync(Cancel);
        Assert.Equal("done", await reset);
        Assert.Equal(Changed, await StateAsync(account));
    }

    /// <summary>Does this while a reset has begun but is not saved, and then lets the reset end.</summary>
    private async Task DuringAResetAsync(Account account, string token, Func<Task> meanwhile)
    {
        await using var other = _database.Open();
        await using var transaction = await other.Database.BeginTransactionAsync(Cancel);
        await other.Database.ExecuteSqlAsync($"""SELECT * FROM "Sessions" WHERE "AccountId" = {account.Id} FOR UPDATE""", Cancel);
        var reset = ResetAsync(_app, token);
        await UntilWaitingAsync(1);

        await meanwhile();

        await transaction.CommitAsync(Cancel);
        Assert.Equal("done", await reset);
    }

    [Fact]
    public async Task ALoginThatHasCheckedTheOldPasswordWaitsForTheResetAndStartsNoSession()
    {
        var (account, token) = await SaveAsync();
        var login = Task.FromResult("");

        await DuringAResetAsync(account, token, async () =>
        {
            login = LogInAsync(account, OldPassword);
            await UntilWaitingAsync(2);
        });

        Assert.Equal("invalid_credentials", await login);
        await using var data = _database.Open();
        Assert.False(await data.Sessions.AnyAsync(one => one.AccountId == account.Id, Cancel));
        Assert.Equal("done", await LogInAsync(account, NewPassword));
    }

    [Fact]
    public async Task ANewResetRequestDuringAResetGetsALinkThatWorks()
    {
        var (account, token) = await SaveAsync();

        await DuringAResetAsync(account, token, async () =>
        {
            Assert.Equal("done", await AskAsync(account));
            await UntilWaitingAsync(2);
        });

        await UntilAsync(() => Task.FromResult(_server.Accepted.Count == 2));
        await using var data = _database.Open();
        var links = await data.EmailLinks.Where(link => link.AccountId == account.Id)
            .OrderBy(link => link.UsedAt == null).ToListAsync(Cancel);
        Assert.Equal(2, links.Count);
        Assert.NotNull(links[0].UsedAt);
        Assert.True(links[1] is { UsedAt: null, ReplacedAt: null });
    }

    // The notice

    [Fact]
    public async Task ANoticeThatWaitsNeverReachesANewAccountWithTheSameAddress()
    {
        var (account, token) = await SaveAsync();
        _server.Answer = _ => "451 Later";
        Assert.Equal("done", await ResetAsync(_app, token));
        await UntilAsync(() => Task.FromResult(_clock.Waits.Contains(TimeSpan.FromSeconds(10))));

        await ChangeAsync(async data =>
        {
            await data.Users.Where(one => one.Id == account.Id).ExecuteDeleteAsync(Cancel);
            data.Users.Add(TestDatabase.NewAccount(email: account.Email));
            await data.SaveChangesAsync(Cancel);
        });
        _server.Answer = _ => "250 OK";
        // A stop runs the try that waits.
        await _app.DisposeAsync();

        Assert.Single(_server.Tries);
        Assert.Empty(_server.Accepted);
    }

    [Fact]
    public async Task ANoticeThatFailsIsSentAgainAndTheResetStays()
    {
        var (account, token) = await SaveAsync();
        _server.Answer = _ => "451 Later";

        Assert.Equal("done", await ResetAsync(_app, token));
        await UntilAsync(() => Task.FromResult(_clock.Waits.Contains(TimeSpan.FromSeconds(10))));
        Assert.Equal(Changed, await StateAsync(account));
        _server.Answer = _ => "250 OK";
        _clock.Advance(TimeSpan.FromSeconds(10));

        await UntilAsync(() => Task.FromResult(!_server.Accepted.IsEmpty));
        using var raw = new MemoryStream(Encoding.UTF8.GetBytes(Assert.Single(_server.Accepted).Raw));
        using var email = await MimeKit.MimeMessage.LoadAsync(raw, Cancel);
        Assert.Equal("Your password was changed", email.Subject);
        Assert.StartsWith(
            """
            The password of your Test Product account was changed. Your account was logged out on all other devices.

            If this was you, you do not need to do anything.

            If this was not you, set a new password now:

            http://web.test/forgot-password

            Also change the password of your email account, because someone else may be able to read your emails.


            """.ReplaceLineEndings("\n"),
            email.TextBody!.ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task AResetThatCannotBeSavedChangesNothingAndSendsNoNotice()
    {
        var (account, token) = await SaveAsync();
        // It fails at the very end, when everything is written and only the commit is left.
        await ChangeAsync(data => data.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION refuse() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE 'refused'; END $$;
            CREATE CONSTRAINT TRIGGER refuse AFTER INSERT ON "SecurityRecords"
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION refuse()
            """, Cancel));
        try
        {
            Assert.Equal("internal_error", await ResetAsync(_app, token));
        }
        finally
        {
            await ChangeAsync(data => data.Database.ExecuteSqlRawAsync("DROP FUNCTION refuse() CASCADE", Cancel));
        }

        Assert.Equal(Unchanged, await StateAsync(account));
        // The link still works.
        Assert.Equal("done", await ResetAsync(_app, token));
        await _app.DisposeAsync();
        Assert.Single(_server.Accepted);
    }
}
