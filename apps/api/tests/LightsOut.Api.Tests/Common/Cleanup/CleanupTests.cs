using LightsOut.Api.Common.Cleanup;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LightsOut.Api.Tests.Common.Cleanup;

/// <summary>
/// What the acceptance tests do not show of one run. The database is shared, so each test looks only at
/// rows of its own.
/// </summary>
[Trait("Needs", "Docker")]
public class CleanupTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static readonly TimeSpan Moment = TimeSpan.FromMilliseconds(1);

    private readonly StoppedClock _clock = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private DateTimeOffset Now => _clock.GetUtcNow();

    private Task CleanAsync() =>
        new CleanupService(database.Services.GetServices<ICleanup>(), _clock, NullLogger<CleanupService>.Instance)
            .DeleteOldAsync(Cancel);

    private async Task SaveAsync(params object[] rows)
    {
        await using var data = database.Open();
        data.AddRange(rows);
        await data.SaveChangesAsync(Cancel);
    }

    private static LoginAttempts AttemptsOf(DateTimeOffset? lockedUntil, params DateTimeOffset[] attempts) =>
        new() { EmailHash = Guid.NewGuid().ToByteArray(), LockedUntil = lockedUntil, Attempts = [.. attempts] };

    private async Task<bool> ExistsAsync<TRow>(params object[] key)
        where TRow : class
    {
        await using var data = database.Open();
        return await data.Set<TRow>().FindAsync(key, Cancel) is not null;
    }

    // The same limits as in LoginLock: an attempt counts for less than 15 minutes.
    [Fact]
    public async Task LoginAttemptsStayWhileThereIsALockOrARecentAttempt()
    {
        var quarter = TimeSpan.FromMinutes(15);
        LoginAttempts[] kept =
        [
            AttemptsOf(Now + Moment),
            AttemptsOf(null, Now - quarter + Moment),
            AttemptsOf(null, Now - (quarter * 2), Now),
            AttemptsOf(Now, Now),
        ];
        LoginAttempts[] deleted =
        [
            AttemptsOf(null),
            AttemptsOf(Now),
            AttemptsOf(null, Now - (quarter * 2), Now - quarter),
            AttemptsOf(Now - quarter, Now - quarter),
        ];
        await SaveAsync([.. kept, .. deleted]);

        await CleanAsync();

        foreach (var row in kept)
        {
            Assert.True(await ExistsAsync<LoginAttempts>(row.EmailHash));
        }

        foreach (var row in deleted)
        {
            Assert.False(await ExistsAsync<LoginAttempts>(row.EmailHash));
        }
    }

    [Fact]
    public async Task ASessionStaysThatIsActiveMeanwhile()
    {
        var account = TestDatabase.NewAccount();
        account.Id = Guid.NewGuid();
        account.EmailConfirmed = true;
        var session = new Session
        {
            KeyHash = Guid.NewGuid().ToByteArray(),
            AccountId = account.Id,
            LastActivityAt = Now - TimeSpan.FromDays(1),
        };
        await SaveAsync(account, session);
        await using var data = database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        // A request that began just before the end of the session, and is a little late.
        await data.Sessions.Where(one => one.KeyHash == session.KeyHash)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.LastActivityAt, Now - Moment), Cancel);

        await CleanAsync();
        await transaction.CommitAsync(Cancel);

        Assert.True(await ExistsAsync<Session>(session.KeyHash));
    }

    [Fact]
    public async Task AnAccountStaysThatIsConfirmedMeanwhile()
    {
        var account = TestDatabase.NewAccount();
        account.Id = Guid.NewGuid();
        account.SignedUpAt = Now - TimeSpan.FromDays(8);
        await SaveAsync(account);
        await using var data = database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.LockAccountAsync(account.NormalizedEmail!, Cancel);
        await data.Users.Where(one => one.Id == account.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.EmailConfirmed, true), Cancel);

        var cleaning = CleanAsync();
        for (var time = 0; !await database.OneWaitsAsync(); time++)
        {
            Assert.True(time < 400, "The cleanup does not wait");
            await Task.Delay(50, Cancel);
        }

        await transaction.CommitAsync(Cancel);
        await cleaning;

        Assert.True(await ExistsAsync<Account>(account.Id));
    }
}
