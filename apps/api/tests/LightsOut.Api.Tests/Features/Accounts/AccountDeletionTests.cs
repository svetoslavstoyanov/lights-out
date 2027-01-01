using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LightsOut.Api.Common.Cleanup;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Accounts.Services;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Tests.Common.Email;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using LightsOut.Api.Tests.Features.Sessions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>
/// What the acceptance tests of deleteAccount do not show: what happens at the same moment, in both
/// orders, and what is left after a failure. The password check itself is in CurrentPasswordTests.
/// </summary>
[Trait("Needs", "Docker")]
public sealed class AccountDeletionTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private const string Password = "violet kettle orbit 9";
    private const string NewPassword = "copper lantern river 4";

    private readonly StoppedClock _clock = new();
    private readonly TestMailServer _server = new();
    // Its own for each test, because the record of a deletion names no account.
    private readonly IPAddress _visitor = new([10, .. RandomNumberGenerator.GetBytes(3)]);
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public AccountDeletionTests(TestDatabase database)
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

    /// <summary>A confirmed account with two sessions, a failed login, a reset link, a held name and two old records.</summary>
    private async Task<Player> SaveAsync()
    {
        var account = TestDatabase.NewAccount(email: $"Mixed-{Guid.NewGuid():N}@example.com");
        account.EmailConfirmed = true;
        account.PasswordHash = await new Argon2idHasher(new SemaphoreSlim(1)).HashAsync(Password);
        await using var data = _database.Open();
        data.Users.Add(account);
        var sessions = new TestSessions(_clock);
        var key = sessions.Add(data, account.Id, stayLoggedIn: false);
        var otherKey = sessions.Add(data, account.Id, stayLoggedIn: true);
        data.LoginAttempts.Add(new LoginAttempts { EmailHash = HashOf(account), Attempts = [_clock.GetUtcNow()] });
        data.ReservedNames.Add(new ReservedName
        {
            AccountId = account.Id,
            NormalizedName = $"H{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
            ReservedAt = _clock.GetUtcNow(),
        });
        for (var record = 0; record < 2; record++)
        {
            data.SecurityRecords.Add(new SecurityRecord
            {
                Type = SecurityRecordType.SignedUp,
                At = _clock.GetUtcNow() - TimeSpan.FromDays(90),
                IpAddress = _visitor,
                AccountId = account.Id,
            });
        }

        await data.SaveChangesAsync(Cancel);
        var link = await new EmailLinks(_clock).AddAsync(data, account.Id, EmailLinkPurpose.ResetPassword, Cancel);
        return new(account, key, otherKey, link.Token);
    }

    private sealed record Player(Account Account, string Key, string OtherKey, string Token);

    private static byte[] HashOf(Account account) => SHA256.HashData(Encoding.UTF8.GetBytes(account.NormalizedEmail!));

    /// <summary>The result is "done" or the code of the error.</summary>
    private async Task<string> SendAsync(
        HttpMethod method, string path, object? body = null, string? key = null, CancellationTokenSource? browser = null)
    {
        using var client = _app.ConnectFrom("127.0.0.1", _visitor.ToString());
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Content = body is null ? null : JsonContent.Create(body);
        if (key is not null)
        {
            request.Headers.Add("Cookie", $"session={key}");
        }

        using var response = await client.SendAsync(request, browser?.Token ?? Cancel);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return response.IsSuccessStatusCode
            ? "done"
            : (await response.Content.ReadFromJsonAsync<JsonElement>(Cancel)).GetProperty("code").GetString()!;
    }

    private Task<string> DeleteAsync(string key, CancellationTokenSource? browser = null) =>
        SendAsync(HttpMethod.Post, "/api/v1/account-deletions", new { password = Password }, key, browser);

    private Task<string> LogInAsync(Account account, string password, string? key = null) =>
        SendAsync(HttpMethod.Post, "/api/v1/sessions", new { email = account.Email, password, stayLoggedIn = false }, key);

    private Task<string> LogOutAsync(string key) => SendAsync(HttpMethod.Delete, "/api/v1/sessions/current", key: key);

    private Task<string> ResetAsync(string token) =>
        SendAsync(HttpMethod.Post, "/api/v1/password-resets", new { token, password = NewPassword });

    private Task<string> SignUpAsync(Account account) => SendAsync(HttpMethod.Post, "/api/v1/accounts", new
    {
        email = account.Email,
        password = NewPassword,
        displayName = $"n{Guid.NewGuid():N}"[..20],
        language = "en",
        isAtLeast16 = true,
        termsVersion = LegalVersions.Terms,
        privacyVersion = LegalVersions.Privacy,
    });

    private Task CleanUpAsync() => new CleanupService(
        _database.Services.GetServices<ICleanup>(), _clock, NullLogger<CleanupService>.Instance)
        .DeleteOldAsync(Cancel);

    private async Task ChangeAsync(Func<AppDbContext, Task> change)
    {
        await using var data = _database.Open();
        await change(data);
    }

    private static async Task UntilAsync(Func<Task<bool>> condition, string problem)
    {
        for (var time = 0; !await condition(); time++)
        {
            Assert.True(time < 500, problem);
            await Task.Delay(20, Cancel);
        }
    }

    /// <summary>Waits until this many queries wait for another transaction.</summary>
    private Task UntilWaitingAsync(int number) => UntilAsync(
        async () =>
        {
            await using var data = _database.Open();
            return await data.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM pg_stat_activity WHERE wait_event_type = 'Lock'
                """).SingleAsync(Cancel) == number;
        },
        $"There were never {number} queries that wait");

    /// <summary>Runs <paramref name="meanwhile"/> while another transaction has done <paramref name="hold"/>.</summary>
    private async Task HoldAsync(Func<AppDbContext, Task> hold, Func<Task> meanwhile)
    {
        await using var other = _database.Open();
        await using var transaction = await other.Database.BeginTransactionAsync(Cancel);
        await hold(other);
        await meanwhile();
        await transaction.RollbackAsync(Cancel);
    }

    private Task HoldSessionsAsync(Account account, Func<Task> meanwhile) => HoldAsync(
        data => data.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Sessions" WHERE "AccountId" = {account.Id} FOR UPDATE""", Cancel),
        meanwhile);

    /// <summary>
    /// Does this while a deletion has deleted everything and waits before its last rows, and then lets
    /// the deletion end.
    /// </summary>
    private async Task DuringADeletionAsync(Player player, Func<Task> meanwhile)
    {
        var deletion = Task.FromResult("");
        await HoldAsync(
            async data =>
            {
                // The deletion adds the same row, so it waits to see whether this one stays.
                data.DeletedAccounts.Add(new() { AccountId = player.Account.Id, DeletedAt = _clock.GetUtcNow() });
                await data.SaveChangesAsync(Cancel);
            },
            async () =>
            {
                deletion = DeleteAsync(player.Key);
                await UntilWaitingAsync(1);
                await meanwhile();
            });
        Assert.Equal("done", await deletion);
    }

    /// <summary>What a deletion changes, in one text.</summary>
    private async Task<string> StateAsync(Account account)
    {
        var (id, hash) = (account.Id, HashOf(account));
        await using var data = _database.Open();
        return string.Join(
            ", ",
            $"{await data.Users.CountAsync(one => one.Id == id, Cancel)} accounts",
            $"{await data.Sessions.CountAsync(one => one.AccountId == id, Cancel)} sessions",
            $"{await data.EmailLinks.CountAsync(one => one.AccountId == id, Cancel)} links",
            $"{await data.ReservedNames.CountAsync(one => one.AccountId == id, Cancel)} names",
            $"{await data.LoginAttempts.CountAsync(one => one.EmailHash == hash, Cancel)} rows of attempts",
            $"{await data.SecurityRecords.CountAsync(one => one.AccountId == id, Cancel)} own records",
            $"{await data.DeletedAccounts.CountAsync(one => one.AccountId == id && one.DeletedAt == _clock.GetUtcNow(), Cancel)} deleted",
            $"{await data.SecurityRecords.CountAsync(one => one.IpAddress == _visitor && one.AccountId == null && one.Type == SecurityRecordType.AccountDeleted, Cancel)} recorded");
    }

    private const string Unchanged = "1 accounts, 2 sessions, 1 links, 1 names, 1 rows of attempts, 2 own records, 0 deleted, 0 recorded";
    private const string Deleted = "0 accounts, 0 sessions, 0 links, 0 names, 0 rows of attempts, 0 own records, 1 deleted, 1 recorded";

    /// <summary>The addresses of the final emails, once everything that waited is sent.</summary>
    private async Task<string[]> FinalEmailsAsync()
    {
        await _app.DisposeAsync();
        return [.. _server.Accepted.Where(one => one.Raw.Contains("Subject: Your account was deleted", StringComparison.Ordinal)).Select(one => one.To)];
    }

    // One deletion

    [Fact]
    public async Task ADeletionRemovesEverythingAndSendsOneEmailToTheAddressAsItWasWritten()
    {
        var player = await SaveAsync();
        Assert.Equal(Unchanged, await StateAsync(player.Account));

        Assert.Equal("done", await DeleteAsync(player.Key));

        Assert.Equal(Deleted, await StateAsync(player.Account));
        Assert.Equal([player.Account.Email!], await FinalEmailsAsync());
    }

    [Fact]
    public async Task AnErrorInTheLastStepChangesNothingAndSendsNothing()
    {
        var player = await SaveAsync();
        // It fails at the very end, when everything is written and only the commit is left.
        await ChangeAsync(data => data.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION refuse() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE 'refused'; END $$;
            CREATE CONSTRAINT TRIGGER refuse AFTER INSERT ON "DeletedAccounts"
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION refuse()
            """, Cancel));
        try
        {
            Assert.Equal("internal_error", await DeleteAsync(player.Key));
        }
        finally
        {
            await ChangeAsync(data => data.Database.ExecuteSqlRawAsync("DROP FUNCTION refuse() CASCADE", Cancel));
        }

        Assert.Equal(Unchanged, await StateAsync(player.Account));
        Assert.Empty(await FinalEmailsAsync());
    }

    [Fact]
    public async Task ADeletionGoesOnWhenTheBrowserHangsUp()
    {
        var player = await SaveAsync();
        using var browser = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        var deletion = Task.FromResult("");
        await HoldSessionsAsync(player.Account, async () =>
        {
            deletion = DeleteAsync(player.Key, browser);
            await UntilWaitingAsync(1);
            await browser.CancelAsync();
            // Long enough to stop the query, if it listened.
            await Task.Delay(300, Cancel);
            await UntilWaitingAsync(1);
        });

        // The test server ends the request of a browser that is gone only when the endpoint has ended.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => deletion);
        Assert.Equal(Deleted, await StateAsync(player.Account));
        Assert.Single(await FinalEmailsAsync());
    }

    // The deletion is first, and the other one waits for it

    [Fact]
    public async Task ALoginDuringADeletionFailsAsForAnUnknownAddress()
    {
        var player = await SaveAsync();
        var login = Task.FromResult("");

        await DuringADeletionAsync(player, async () =>
        {
            login = LogInAsync(player.Account, Password);
            await UntilWaitingAsync(2);
        });

        Assert.Equal("invalid_credentials", await login);
        // The attempt was counted after the deletion, as for any address without an account.
        Assert.Equal(Deleted.Replace("0 rows", "1 rows", StringComparison.Ordinal), await StateAsync(player.Account));
    }

    [Fact]
    public async Task ALogoutDuringADeletionSucceedsWithoutARecord()
    {
        var player = await SaveAsync();
        var logout = Task.FromResult("");

        await DuringADeletionAsync(player, async () =>
        {
            logout = LogOutAsync(player.OtherKey);
            await UntilWaitingAsync(2);
        });

        Assert.Equal("done", await logout);
        Assert.Equal(Deleted, await StateAsync(player.Account));
        await ChangeAsync(async data => Assert.False(await data.SecurityRecords.AnyAsync(
            one => one.IpAddress == _visitor && one.Type == SecurityRecordType.LoggedOut, Cancel)));
    }

    [Fact]
    public async Task AResetDuringADeletionFindsItsLinkUnknown()
    {
        var player = await SaveAsync();
        var reset = Task.FromResult("");

        await DuringADeletionAsync(player, async () =>
        {
            reset = ResetAsync(player.Token);
            await UntilWaitingAsync(2);
        });

        Assert.Equal("link_unknown", await reset);
        Assert.Equal(Deleted, await StateAsync(player.Account));
    }

    [Fact]
    public async Task ASignUpDuringADeletionCreatesANewAccount()
    {
        var player = await SaveAsync();
        var signUp = Task.FromResult("");

        await DuringADeletionAsync(player, async () =>
        {
            signUp = SignUpAsync(player.Account);
            await UntilWaitingAsync(2);
        });

        Assert.Equal("done", await signUp);
        Assert.Equal(Deleted, await StateAsync(player.Account));
        await ChangeAsync(async data =>
        {
            var next = await data.Users.SingleAsync(one => one.NormalizedEmail == player.Account.NormalizedEmail, Cancel);
            Assert.False(next.EmailConfirmed);
            Assert.False(await data.ReservedNames.AnyAsync(one => one.AccountId == next.Id, Cancel));
        });
    }

    [Fact]
    public async Task ACleanupDuringADeletionDoesNotWaitAndLeavesItsRecordsForTheNextRun()
    {
        var player = await SaveAsync();

        await DuringADeletionAsync(player, () => CleanUpAsync().WaitAsync(TimeSpan.FromSeconds(20), Cancel));

        Assert.Equal(Deleted, await StateAsync(player.Account));
        Assert.Equal(2, await OldRecordsAsync());
        await CleanUpAsync();
        Assert.Equal(0, await OldRecordsAsync());
    }

    private async Task<int> OldRecordsAsync()
    {
        await using var data = _database.Open();
        return await data.SecurityRecords.CountAsync(
            one => one.IpAddress == _visitor && one.Type == SecurityRecordType.SignedUp, Cancel);
    }

    [Fact]
    public async Task ASecondDeletionThatCountsItsAttemptAfterTheFirstAsksForALogin()
    {
        var player = await SaveAsync();
        var second = Task.FromResult("");

        await DuringADeletionAsync(player, async () =>
        {
            second = DeleteAsync(player.OtherKey);
            await UntilWaitingAsync(2);
        });

        Assert.Equal("not_logged_in", await second);
        Assert.Equal(Deleted, await StateAsync(player.Account));
        Assert.Single(await FinalEmailsAsync());
    }

    [Fact]
    public async Task OfTwoDeletionsThatHaveCheckedThePasswordOnlyOneDeletes()
    {
        var player = await SaveAsync();
        Task<string>[] deletions = [];

        await HoldAsync(data => data.LockAccountByIdAsync(player.Account.Id, Cancel), async () =>
        {
            deletions = [DeleteAsync(player.Key), DeleteAsync(player.OtherKey)];
            await UntilWaitingAsync(2);
        });

        Assert.Equal(["done", "not_logged_in"], (await Task.WhenAll(deletions)).Order(StringComparer.Ordinal));
        Assert.Equal(Deleted, await StateAsync(player.Account));
        Assert.Single(await FinalEmailsAsync());
    }

    // The other one is first, and the deletion waits for it

    [Theory]
    [InlineData("login")]
    [InlineData("logout")]
    [InlineData("sign-up")]
    public async Task ADeletionWaitsForWhatIsFirstAndStillLeavesNothing(string first)
    {
        var player = await SaveAsync();
        var id = player.Account.Id;
        var (other, deletion) = (Task.FromResult(""), Task.FromResult(""));

        // Each of them waits for this after it has locked the account.
        await HoldAsync(
            data => first == "sign-up"
                ? data.Database.ExecuteSqlAsync($"""SELECT 1 FROM "ReservedNames" WHERE "AccountId" = {id} FOR UPDATE""", Cancel)
                : data.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Sessions" WHERE "AccountId" = {id} FOR UPDATE""", Cancel),
            async () =>
            {
                other = first switch
                {
                    "login" => LogInAsync(player.Account, Password, player.OtherKey),
                    "logout" => LogOutAsync(player.OtherKey),
                    _ => SignUpAsync(player.Account),
                };
                await UntilWaitingAsync(1);
                deletion = DeleteAsync(player.Key);
                await UntilWaitingAsync(2);
            });

        Assert.Equal("done", await other);
        Assert.Equal("done", await deletion);
        Assert.Equal(Deleted, await StateAsync(player.Account));
    }

    [Fact]
    public async Task ADeletionThatHasCheckedTheOldPasswordIsRefusedAfterAReset()
    {
        var player = await SaveAsync();
        var (reset, deletion) = (Task.FromResult(""), Task.FromResult(""));

        await HoldSessionsAsync(player.Account, async () =>
        {
            reset = ResetAsync(player.Token);
            await UntilWaitingAsync(1);
            deletion = DeleteAsync(player.Key);
            await UntilWaitingAsync(2);
        });

        Assert.Equal("done", await reset);
        Assert.Equal("wrong_password", await deletion);
        Assert.StartsWith("1 accounts, 0 sessions", await StateAsync(player.Account), StringComparison.Ordinal);
        Assert.Equal("done", await LogInAsync(player.Account, NewPassword));
        Assert.Empty(await FinalEmailsAsync());
    }

    [Fact]
    public async Task ADeletionWaitsForACleanupThatDeletesItsRecords()
    {
        const int Gate = 7;
        // PostgreSQL may lock and delete the records one by one, so the first one must be this player's
        // and not one that another test left.
        await CleanUpAsync();
        var player = await SaveAsync();
        // Holds the cleanup at the first record, which it has locked.
        await ChangeAsync(data => data.Database.ExecuteSqlRawAsync($"""
            CREATE FUNCTION wait() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN PERFORM pg_advisory_xact_lock_shared({Gate}); RETURN OLD; END $$;
            CREATE TRIGGER wait BEFORE DELETE ON "SecurityRecords" FOR EACH ROW EXECUTE FUNCTION wait()
            """, Cancel));
        try
        {
            var (cleanup, deletion) = (Task.CompletedTask, Task.FromResult(""));

            await HoldAsync(data => data.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({Gate})", Cancel), async () =>
            {
                cleanup = CleanUpAsync();
                await UntilWaitingAsync(1);
                deletion = DeleteAsync(player.Key);
                await UntilWaitingAsync(2);
            });

            await cleanup;
            Assert.Equal("done", await deletion);
            Assert.Equal(Deleted, await StateAsync(player.Account));
            // The deletion may have changed the second record first, and then the next run deletes it.
            Assert.InRange(await OldRecordsAsync(), 0, 1);
        }
        finally
        {
            await ChangeAsync(data => data.Database.ExecuteSqlRawAsync("DROP FUNCTION wait() CASCADE", Cancel));
        }
    }

    // After a restore

    /// <summary>The statement of contracts/restore.md in 003, which must stay the same.</summary>
    private const string AfterARestore =
        """DELETE FROM "Accounts" WHERE "Id" IN (SELECT "AccountId" FROM "DeletedAccounts");""";

    /// <summary>All rows of an account, as a backup from now would have them.</summary>
    private async Task<object[]> CopyAsync(Account account)
    {
        var (id, hash) = (account.Id, HashOf(account));
        await using var data = _database.Open();
        return
        [
            await data.Users.AsNoTracking().SingleAsync(one => one.Id == id, Cancel),
            .. await data.Sessions.AsNoTracking().Where(one => one.AccountId == id).ToListAsync(Cancel),
            .. await data.EmailLinks.AsNoTracking().Where(one => one.AccountId == id).ToListAsync(Cancel),
            .. await data.ReservedNames.AsNoTracking().Where(one => one.AccountId == id).ToListAsync(Cancel),
            .. await data.LoginAttempts.AsNoTracking().Where(one => one.EmailHash == hash).ToListAsync(Cancel),
            .. await data.SecurityRecords.AsNoTracking().Where(one => one.AccountId == id).ToListAsync(Cancel),
        ];
    }

    [Fact]
    public async Task AnAccountFromAnOlderBackupIsDeletedAgainAndNoOther()
    {
        var player = await SaveAsync();
        var other = await SaveAsync();
        var backup = await CopyAsync(player.Account);
        Assert.Equal("done", await DeleteAsync(player.Key));
        var later = await SaveAsync();
        await ChangeAsync(async data =>
        {
            // The backup has the records as they were before the deletion.
            await data.SecurityRecords.Where(one => one.IpAddress == _visitor && one.AccountId == null).ExecuteDeleteAsync(Cancel);
            data.AddRange(backup);
            // Created and deleted after the backup, so only the list knows it.
            data.DeletedAccounts.Add(new() { AccountId = Guid.NewGuid(), DeletedAt = _clock.GetUtcNow() });
            await data.SaveChangesAsync(Cancel);
        });
        Assert.Equal(
            Unchanged.Replace("0 deleted", "1 deleted", StringComparison.Ordinal), await StateAsync(player.Account));

        await ChangeAsync(async data => Assert.Equal(1, await data.Database.ExecuteSqlRawAsync(AfterARestore, Cancel)));

        // The attempts name no account. The cleanup deletes them.
        Assert.Equal(
            "0 accounts, 0 sessions, 0 links, 0 names, 1 rows of attempts, 0 own records, 1 deleted, 0 recorded",
            await StateAsync(player.Account));
        // Two of each account, also of the deleted one.
        Assert.Equal(6, await OldRecordsAsync());
        Assert.Equal(Unchanged, await StateAsync(other.Account));
        Assert.Equal(Unchanged, await StateAsync(later.Account));

        _clock.Advance(TimeSpan.FromMinutes(15));
        await CleanUpAsync();
        Assert.Contains("0 rows of attempts", await StateAsync(player.Account), StringComparison.Ordinal);
    }
}
