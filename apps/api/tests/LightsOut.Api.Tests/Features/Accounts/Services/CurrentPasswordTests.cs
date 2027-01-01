using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Services;
using LightsOut.Api.Features.Sessions.Contracts;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Features.Sessions.Repositories;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using LightsOut.Api.Tests.Features.Sessions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Features.Accounts.Services;

/// <summary>The steps of research.md 1 in 003. The steps of the lock itself are in LoginLockTests.</summary>
[Trait("Needs", "Docker")]
public sealed class CurrentPasswordTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private const string Password = "violet kettle orbit 9";
    private const string WrongPassword = "copper lantern river 4";

    private static readonly IPAddress Visitor = IPAddress.Parse("192.0.2.1");

    private readonly StoppedClock _clock = new();
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;
    private int _worked;

    public CurrentPasswordTests(TestDatabase database)
    {
        _database = database;
        _api = new TestApi(database.Port);
        _app = _api.WithEndpoints(_ => { }, _clock);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static Task<string> HashAsync(string password) => new Argon2idHasher(new SemaphoreSlim(1)).HashAsync(password);

    private async Task<Account> SaveAsync()
    {
        var account = TestDatabase.NewAccount();
        account.Id = Guid.NewGuid();
        account.PasswordHash = await HashAsync(Password);
        account.EmailConfirmed = true;
        await using var data = _database.Open();
        data.Users.Add(account);
        await data.SaveChangesAsync(Cancel);
        return account;
    }

    /// <summary>The status and code of the refusal and its time to wait, or null if the work is done.</summary>
    private async Task<(int Status, string Code, int? Wait)?> ConfirmAsync(
        Account account, string password, Func<AppDbContext, ProblemHttpResult?>? end = null, SemaphoreSlim? places = null)
    {
        // As one request uses them.
        await using var request = _app.Services.CreateAsyncScope();
        var data = request.ServiceProvider.GetRequiredService<AppDbContext>();
        var refusal = await new CurrentPassword(
                new Transactions(data),
                new AccountRepository(data),
                request.ServiceProvider.GetRequiredService<ILoginLock>(),
                new Argon2idHasher(places ?? new SemaphoreSlim(1)))
            .ConfirmAsync(account.Id, password, Visitor, async current =>
            {
                _worked++;
                // One change that is made at once, and one that is still to be saved.
                await data.Users.Where(one => one.Id == current.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(one => one.Language, "changed"), Cancel);
                new SecurityRecorder(data, _clock).Add(SecurityRecordType.PasswordReset, Visitor, current.Id);
                return end?.Invoke(data);
            });
        if (refusal is null)
        {
            return null;
        }

        // The answer that the caller would send.
        await using var scope = _database.Services.CreateAsyncScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Response.Body = new MemoryStream();
        // The error has its trace ID.
        using var activity = new Activity("test").Start();
        await refusal.ExecuteAsync(http);
        http.Response.Body.Position = 0;
        var error = await JsonSerializer.DeserializeAsync<JsonElement>(http.Response.Body, cancellationToken: Cancel);
        var wait = http.Response.Headers.RetryAfter.ToString();
        return (http.Response.StatusCode, error.GetProperty("code").GetString()!,
            wait.Length == 0 ? null : int.Parse(wait, CultureInfo.InvariantCulture));
    }

    private static byte[] HashOf(Account account) => SHA256.HashData(Encoding.UTF8.GetBytes(account.NormalizedEmail!));

    private async Task<LoginAttempts?> AttemptsAsync(Account account)
    {
        var hash = HashOf(account);
        await using var data = _database.Open();
        return await data.LoginAttempts.SingleOrDefaultAsync(one => one.EmailHash == hash, Cancel);
    }

    private async Task<SecurityRecordType[]> RecordsAsync(Account account)
    {
        await using var data = _database.Open();
        var records = await data.SecurityRecords.Where(one => one.AccountId == account.Id).ToListAsync(Cancel);
        Assert.All(records, one => Assert.Equal((Visitor, _clock.GetUtcNow()), (one.IpAddress, one.At)));
        return [.. records.Select(one => one.Type).Order()];
    }

    private async Task<string> LanguageAsync(Account account)
    {
        await using var data = _database.Open();
        return (await data.Users.SingleAsync(one => one.Id == account.Id, Cancel)).Language;
    }

    private async Task WaitUntilBlockedAsync(Task answer)
    {
        while (!await _database.OneWaitsAsync())
        {
            Assert.False(answer.IsCompleted, "The check did not wait for the other transaction");
            await Task.Delay(20, Cancel);
        }
    }

    [Fact]
    public async Task TheRightPasswordClearsTheAttemptsAndSavesTheWork()
    {
        var account = await SaveAsync();
        for (var time = 0; time < 4; time++)
        {
            Assert.Equal((400, "wrong_password", null), await ConfirmAsync(account, WrongPassword));
        }

        Assert.Equal(4, (await AttemptsAsync(account))!.Attempts.Count);
        Assert.Equal(0, _worked);

        Assert.Null(await ConfirmAsync(account, Password));

        Assert.Null(await AttemptsAsync(account));
        Assert.Equal("changed", await LanguageAsync(account));
        Assert.Equal(1, (await RecordsAsync(account)).Count(one => one == SecurityRecordType.PasswordReset));
    }

    [Fact]
    public async Task TheFifthWrongPasswordStartsTheLockAndLeavesTheSession()
    {
        var account = await SaveAsync();
        await using var data = _database.Open();
        new TestSessions(_clock).Add(data, account.Id, stayLoggedIn: false);
        await data.SaveChangesAsync(Cancel);

        for (var time = 0; time < 5; time++)
        {
            Assert.Equal((400, "wrong_password", null), await ConfirmAsync(account, WrongPassword));
        }

        Assert.Equal((429, "login_locked", 900), await ConfirmAsync(account, Password));
        Assert.Equal(_clock.GetUtcNow() + TimeSpan.FromMinutes(15), (await AttemptsAsync(account))!.LockedUntil);
        SecurityRecordType[] expected = [.. Enumerable.Repeat(SecurityRecordType.LoginFailed, 5), SecurityRecordType.LoginLocked];
        Assert.Equal(expected.Order(), await RecordsAsync(account));
        Assert.Equal(1, await data.Sessions.CountAsync(one => one.AccountId == account.Id, Cancel));
        Assert.Equal(0, _worked);

        _clock.Advance(TimeSpan.FromMinutes(15));
        Assert.Null(await ConfirmAsync(account, Password));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WorkThatRefusesOrFailsChangesNothingButTheCounter(bool refuses)
    {
        var account = await SaveAsync();

        if (refuses)
        {
            Assert.Equal((401, "not_logged_in", null), await ConfirmAsync(
                account, Password, _ => ApiErrors.Problem(StatusCodes.Status401Unauthorized, "not_logged_in")));
        }
        else
        {
            await Assert.ThrowsAsync<TimeoutException>(
                () => ConfirmAsync(account, Password, _ => throw new TimeoutException()));
        }

        Assert.Equal(1, _worked);
        Assert.Equal("en", await LanguageAsync(account));
        Assert.Empty(await RecordsAsync(account));
        Assert.Single((await AttemptsAsync(account))!.Attempts);
    }

    [Fact]
    public async Task NothingIsLockedWhileThePasswordIsChecked()
    {
        var account = await SaveAsync();
        using var places = new SemaphoreSlim(0);

        var answer = ConfirmAsync(account, Password, places: places);
        while (await AttemptsAsync(account) is null)
        {
            Assert.False(answer.IsCompleted, "The attempt was not counted before the check");
            await Task.Delay(20, Cancel);
        }

        // Until it waits for its place.
        await Task.Delay(300, Cancel);
        Assert.False(answer.IsCompleted);
        await using (var data = _database.Open())
        {
            Assert.Equal(0, await data.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM pg_stat_activity WHERE state LIKE 'idle in transaction%'
                """).SingleAsync(Cancel));
        }

        places.Release();
        Assert.Null(await answer);
    }

    [Theory]
    // As a login does it when the settings of the hash have changed.
    [InlineData(Password)]
    [InlineData(WrongPassword)]
    public async Task AHashThatChangesDuringTheCheckIsCheckedAgain(string newPassword)
    {
        var account = await SaveAsync();
        var newHash = await HashAsync(newPassword);
        await using var data = _database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.Users.Where(one => one.Id == account.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.PasswordHash, newHash), Cancel);

        // It checks the old hash, and then waits for the account.
        var answer = ConfirmAsync(account, Password);
        await WaitUntilBlockedAsync(answer);
        await transaction.CommitAsync(Cancel);

        if (newPassword == Password)
        {
            Assert.Null(await answer);
            Assert.Equal(1, _worked);
            Assert.Null(await AttemptsAsync(account));
        }
        else
        {
            Assert.Equal((400, "wrong_password", null), await answer);
            Assert.Equal(0, _worked);
            Assert.Single((await AttemptsAsync(account))!.Attempts);
            Assert.Equal([SecurityRecordType.LoginFailed], await RecordsAsync(account));
        }
    }

    [Theory]
    [InlineData("counted", false)]
    [InlineData("counted", true)]
    [InlineData("right", false)]
    [InlineData("right", true)]
    [InlineData("wrong", false)]
    [InlineData("wrong", true)]
    public async Task AnAccountDeletedMeanwhileLeavesNoAttemptsBehind(string moment, bool signedUpAgain)
    {
        var account = await SaveAsync();
        // Its row is what the next attempt waits for, if the deletion has it already.
        Assert.Equal("wrong_password", (await ConfirmAsync(account, WrongPassword))?.Code);
        await using var data = _database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.Users.Where(one => one.Id == account.Id).ExecuteDeleteAsync(Cancel);
        if (moment == "counted")
        {
            await new LoginAttemptRepository(data).DeleteAsync(HashOf(account));
        }

        var answer = ConfirmAsync(account, moment == "wrong" ? WrongPassword : Password);
        await WaitUntilBlockedAsync(answer);
        await new LoginAttemptRepository(data).DeleteAsync(HashOf(account));
        var next = TestDatabase.NewAccount(email: account.Email);
        next.Id = Guid.NewGuid();
        next.PasswordHash = account.PasswordHash;
        if (signedUpAgain)
        {
            data.Users.Add(next);
            await data.SaveChangesAsync(Cancel);
        }

        await transaction.CommitAsync(Cancel);

        Assert.Equal((401, "not_logged_in", null), await answer);
        Assert.Null(await AttemptsAsync(account));
        Assert.Equal(0, _worked);
        // The new account has the same address and password, and is still another one.
        Assert.Empty(await RecordsAsync(next));
    }

    [Fact]
    public async Task AnAccountThatIsGoneBeforeTheCheckCountsNoAttempt()
    {
        var account = TestDatabase.NewAccount();
        account.Id = Guid.NewGuid();

        Assert.Equal((401, "not_logged_in", null), await ConfirmAsync(account, Password));

        Assert.Null(await AttemptsAsync(account));
    }
}
