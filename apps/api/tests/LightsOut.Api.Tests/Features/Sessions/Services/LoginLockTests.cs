using LightsOut.Api.Features.Sessions.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using LightsOut.Api.Accounts;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Features.Sessions.Services;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Features.Sessions.Services;

/// <summary>The steps under "Login attempts" in data-model.md. The database is shared, so each test has its own address.</summary>
[Trait("Needs", "Docker")]
public sealed class LoginLockTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private static readonly IPAddress Visitor = IPAddress.Parse("192.0.2.1");

    private readonly StoppedClock _clock = new();
    // There is no account with it, unless a test saves one.
    private readonly string _email = $"{Guid.NewGuid():N}@example.com".ToUpperInvariant();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public LoginLockTests(TestDatabase database)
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

    // Each call has a scope of its own, as in a request.
    private async Task<TimeSpan?> TryStartAsync()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ILoginLock>().TryStartAsync(_email);
    }

    private async Task SaveFailureAsync(IPAddress visitor)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ILoginLock>().FailAsync(_email, visitor);
    }

    private async Task ForgetAsync()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ILoginLock>().ForgetAsync(_email);
    }

    private async Task<TimeSpan?> FailAsync()
    {
        var wait = await TryStartAsync();
        if (wait is null)
        {
            await SaveFailureAsync(Visitor);
        }

        return wait;
    }

    private async Task FailTimesAsync(int times)
    {
        for (var time = 0; time < times; time++)
        {
            Assert.Null(await FailAsync());
        }
    }

    private async Task<LoginAttempts[]> RowsAsync()
    {
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(_email));
        await using var data = _database.Open();
        return await data.LoginAttempts.Where(one => one.EmailHash == hash).ToArrayAsync(Cancel);
    }

    [Fact]
    public async Task TheFifthWrongPasswordLocksFor15MinutesAndThenThereAre5More()
    {
        await FailTimesAsync(5);

        Assert.Equal(TimeSpan.FromMinutes(15), await TryStartAsync());
        _clock.Advance(TimeSpan.FromMinutes(14));
        Assert.Equal(TimeSpan.FromMinutes(1), await TryStartAsync());
        var row = Assert.Single(await RowsAsync());
        Assert.Empty(row.Attempts);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await FailTimesAsync(5);
        Assert.Equal(TimeSpan.FromMinutes(15), await TryStartAsync());
    }

    [Fact]
    public async Task AnAttemptCountsFor15Minutes()
    {
        await FailTimesAsync(1);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await FailTimesAsync(3);
        _clock.Advance(TimeSpan.FromMinutes(14));

        // The first one no longer counts, so this is the fourth.
        await FailTimesAsync(1);
        await FailTimesAsync(1);

        Assert.NotNull(await TryStartAsync());
    }

    // Also when the API stops before it knows whether the passwords were right.
    [Fact]
    public async Task AttemptsCountBeforeTheirPasswordIsChecked()
    {
        for (var time = 0; time < 5; time++)
        {
            Assert.Null(await TryStartAsync());
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        // Until the first of them no longer counts.
        Assert.Equal(TimeSpan.FromMinutes(10), await TryStartAsync());
        Assert.Null(Assert.Single(await RowsAsync()).LockedUntil);
        _clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Null(await TryStartAsync());
    }

    [Theory]
    // At first, there is no row that they could lock.
    [InlineData(0, 5)]
    [InlineData(3, 2)]
    public async Task OfAttemptsAtTheSameMomentOnlyThoseThatAreLeftMayStart(int before, int left)
    {
        await FailTimesAsync(before);

        var waits = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => TryStartAsync()));

        Assert.Equal(left, waits.Count(wait => wait is null));
        Assert.Equal(5, Assert.Single(await RowsAsync()).Attempts.Count);
    }

    // A right password deletes the row while others look for it.
    [Fact]
    public async Task AttemptsNeverFailWhileTheRowComesAndGoes()
    {
        await Task.WhenAll(Enumerable.Range(0, 20).Select(async number =>
        {
            for (var time = 0; time < 10; time++)
            {
                await TryStartAsync();
                if (number % 2 == 0)
                {
                    await ForgetAsync();
                }
            }
        }));
    }

    [Fact]
    public async Task ARightPasswordForgetsTheAttempts()
    {
        await FailTimesAsync(4);
        Assert.Null(await TryStartAsync());

        await ForgetAsync();

        Assert.Empty(await RowsAsync());
        await FailTimesAsync(4);
    }

    [Fact]
    public async Task FailuresAreRecordedWithTheAccountAndTheLockOnce()
    {
        var account = TestDatabase.NewAccount(email: _email);
        await using var data = _database.Open();
        data.Users.Add(account);
        await data.SaveChangesAsync(Cancel);

        var waits = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => FailAsync()));

        Assert.Equal(5, waits.Count(wait => wait is null));
        var records = await data.SecurityRecords.Where(one => one.AccountId == account.Id).ToListAsync(Cancel);
        Assert.Equal(5, records.Count(one => one.Type == SecurityRecordType.LoginFailed));
        Assert.Single(records, one => one.Type == SecurityRecordType.LoginLocked);
        Assert.Equal(6, records.Count);
        Assert.All(records, one => Assert.Equal((Visitor, _clock.GetUtcNow()), (one.IpAddress, one.At)));
    }

    [Fact]
    public async Task AnAddressWithoutAnAccountIsRecordedWithoutOne()
    {
        // Only this test uses this address.
        var visitor = IPAddress.Parse("192.0.2.77");
        Assert.Null(await TryStartAsync());

        await SaveFailureAsync(visitor);

        await using var data = _database.Open();
        var record = await data.SecurityRecords.SingleAsync(one => one.IpAddress == visitor, Cancel);
        Assert.Equal((SecurityRecordType.LoginFailed, null), (record.Type, record.AccountId));
    }
}
