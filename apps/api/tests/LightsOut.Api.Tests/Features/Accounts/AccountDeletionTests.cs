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
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using LightsOut.Api.Tests.Features.Sessions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>
/// What the acceptance tests of deleteAccount do not show: a deletion that waits for something else, and
/// the restore of a backup. The password check itself is in CurrentPasswordTests.
/// </summary>
[Trait("Needs", "Docker")]
public sealed class AccountDeletionTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private const string Password = "violet kettle orbit 9";
    private const string NewPassword = "copper lantern river 4";

    private readonly StoppedClock _clock = new();
    // Its own for each test, because the record of a deletion names no account.
    private readonly IPAddress _visitor = new([10, .. RandomNumberGenerator.GetBytes(3)]);
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public AccountDeletionTests(TestDatabase database)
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
        var heldName = $"H{Guid.NewGuid():N}"[..20].ToUpperInvariant();
        data.ReservedNames.Add(new ReservedName
        {
            AccountId = account.Id,
            NormalizedName = heldName,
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
        await TestLinks.In(data, _clock).AddAsync(account.Id, EmailLinkPurpose.ResetPassword, Cancel);
        return new(account, key, otherKey, heldName);
    }

    private sealed record Player(Account Account, string Key, string OtherKey, string HeldName);

    private static byte[] HashOf(Account account) => SHA256.HashData(Encoding.UTF8.GetBytes(account.NormalizedEmail!));

    /// <summary>The result is "done" or the code of the error.</summary>
    private async Task<string> SendAsync(HttpMethod method, string path, object? body = null, string? key = null)
    {
        using var client = _app.ConnectFrom("127.0.0.1", _visitor.ToString());
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Content = body is null ? null : JsonContent.Create(body);
        if (key is not null)
        {
            request.Headers.Add("Cookie", $"session={key}");
        }

        using var response = await client.SendAsync(request, Cancel);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return response.IsSuccessStatusCode
            ? "done"
            : (await response.Content.ReadFromJsonAsync<JsonElement>(Cancel)).GetProperty("code").GetString()!;
    }

    private Task<string> DeleteAsync(string key) =>
        SendAsync(HttpMethod.Post, "/api/v1/account-deletions", new { password = Password }, key);

    private Task<string> LogInAsync(Account account, string key) => SendAsync(
        HttpMethod.Post, "/api/v1/sessions", new { email = account.Email, password = Password, stayLoggedIn = false }, key);

    private Task<string> ChangeNameAsync(string key, string name) =>
        SendAsync(HttpMethod.Post, "/api/v1/display-name-changes", new { displayName = name }, key);

    private Task<string> LogOutAsync(string key) => SendAsync(HttpMethod.Delete, "/api/v1/sessions/current", key: key);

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

    /// <summary>Runs <paramref name="meanwhile"/> while another transaction has done <paramref name="hold"/>.</summary>
    private async Task HoldAsync(Func<AppDbContext, Task> hold, Func<Task> meanwhile)
    {
        await using var other = _database.Open();
        await using var transaction = await other.Database.BeginTransactionAsync(Cancel);
        await hold(other);
        await meanwhile();
        await transaction.RollbackAsync(Cancel);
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

    private async Task<int> OldRecordsAsync()
    {
        await using var data = _database.Open();
        return await data.SecurityRecords.CountAsync(
            one => one.IpAddress == _visitor && one.Type == SecurityRecordType.SignedUp, Cancel);
    }

    [Theory]
    [InlineData("login")]
    [InlineData("logout")]
    [InlineData("sign-up")]
    [InlineData("name change")]
    public async Task ADeletionWaitsForWhatIsFirstAndStillLeavesNothing(string first)
    {
        var player = await SaveAsync();
        var id = player.Account.Id;
        var (other, deletion) = (Task.FromResult(""), Task.FromResult(""));

        // Each of them waits for this after it has locked the account.
        await HoldAsync(
            data => first is "sign-up" or "name change"
                ? data.Database.ExecuteSqlAsync($"""SELECT 1 FROM "ReservedNames" WHERE "AccountId" = {id} FOR UPDATE""", Cancel)
                : data.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Sessions" WHERE "AccountId" = {id} FOR UPDATE""", Cancel),
            async () =>
            {
                other = first switch
                {
                    "login" => LogInAsync(player.Account, player.OtherKey),
                    "logout" => LogOutAsync(player.OtherKey),
                    "name change" => ChangeNameAsync(player.OtherKey, player.HeldName),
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
