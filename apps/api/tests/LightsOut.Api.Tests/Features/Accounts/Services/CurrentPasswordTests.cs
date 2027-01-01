using System.Net;
using System.Security.Cryptography;
using System.Text;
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
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Features.Accounts.Services;

/// <summary>
/// What happens when the account changes while its password is checked, see research.md 1 in 003. The
/// acceptance tests show the rest.
/// </summary>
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

    /// <summary>The status of the refusal, or null if the work is done.</summary>
    private async Task<int?> ConfirmAsync(Account account, string password)
    {
        // As one request uses them.
        await using var request = _app.Services.CreateAsyncScope();
        var data = request.ServiceProvider.GetRequiredService<AppDbContext>();
        var refusal = await new CurrentPassword(
                new Transactions(data),
                new AccountRepository(data),
                request.ServiceProvider.GetRequiredService<ILoginLock>(),
                new Argon2idHasher(new SemaphoreSlim(1)))
            .ConfirmAsync(account.Id, password, Visitor, _ =>
            {
                _worked++;
                return Task.FromResult<ProblemHttpResult?>(null);
            });
        return refusal?.StatusCode;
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

    private async Task WaitUntilBlockedAsync(Task answer)
    {
        while (!await _database.OneWaitsAsync())
        {
            Assert.False(answer.IsCompleted, "The check did not wait for the other transaction");
            await Task.Delay(20, Cancel);
        }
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
            Assert.Equal(400, await answer);
            Assert.Equal(0, _worked);
            Assert.Single((await AttemptsAsync(account))!.Attempts);
            Assert.Equal([SecurityRecordType.LoginFailed], await RecordsAsync(account));
        }
    }

    [Theory]
    [InlineData("counted")]
    [InlineData("right")]
    [InlineData("wrong")]
    public async Task AnAccountDeletedMeanwhileLeavesNoAttemptsBehind(string moment)
    {
        var account = await SaveAsync();
        // Its row is what the next attempt waits for, if the deletion has it already.
        Assert.Equal(400, await ConfirmAsync(account, WrongPassword));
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
        data.Users.Add(next);
        await data.SaveChangesAsync(Cancel);
        await transaction.CommitAsync(Cancel);

        Assert.Equal(401, await answer);
        Assert.Null(await AttemptsAsync(account));
        Assert.Equal(0, _worked);
        // The new account has the same address and password, and is still another one.
        Assert.Empty(await RecordsAsync(next));
    }
}
