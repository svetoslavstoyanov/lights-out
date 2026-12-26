using System.Net;
using LightsOut.Api.Accounts;
using LightsOut.Api.Cleanup;
using LightsOut.Api.Data;
using LightsOut.Api.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Cleanup;

/// <summary>
/// What one run deletes, and what may happen at the same moment. The database is shared, so each test
/// looks only at rows of its own.
/// </summary>
[Trait("Needs", "Docker")]
public class CleanupTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static readonly IPAddress Visitor = IPAddress.Parse("192.0.2.1");
    private static readonly TimeSpan Moment = TimeSpan.FromMilliseconds(1);

    private readonly StoppedClock _clock = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private DateTimeOffset Now => _clock.GetUtcNow();

    private IDbContextFactory<AppDbContext> Databases =>
        database.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();

    private Task CleanAsync() => new CleanupService(Databases, _clock).DeleteOldAsync(Cancel);

    private async Task SaveAsync(params object[] rows)
    {
        await using var data = database.Open();
        data.AddRange(rows);
        await data.SaveChangesAsync(Cancel);
    }

    private Account AccountOf(TimeSpan age, bool confirmed = false)
    {
        var account = TestDatabase.NewAccount();
        account.Id = Guid.NewGuid();
        account.SignedUpAt = Now - age;
        account.EmailConfirmed = confirmed;
        return account;
    }

    private ReservedName ReservedBy(Account account, TimeSpan age) => new()
    {
        AccountId = account.Id,
        NormalizedName = $"R{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
        ReservedAt = Now - age,
    };

    private EmailLink LinkOf(Account account, TimeSpan expiredFor) => new()
    {
        Id = Guid.NewGuid(),
        AccountId = account.Id,
        TokenHash = Guid.NewGuid().ToByteArray(),
        CreatedAt = Now - expiredFor - TimeSpan.FromHours(24),
        ExpiresAt = Now - expiredFor,
    };

    private static LoginAttempts AttemptsOf(DateTimeOffset? lockedUntil, params DateTimeOffset[] attempts) =>
        new() { EmailHash = Guid.NewGuid().ToByteArray(), LockedUntil = lockedUntil, Attempts = [.. attempts] };

    private SecurityRecord RecordOf(Account? account, TimeSpan age) =>
        new() { Type = SecurityRecordType.SignedUp, At = Now - age, IpAddress = Visitor, AccountId = account?.Id };

    private async Task<bool> ExistsAsync<TRow>(params object[] key)
        where TRow : class
    {
        await using var data = database.Open();
        return await data.Set<TRow>().FindAsync(key, Cancel) is not null;
    }

    [Fact]
    public async Task UnconfirmedAccountsAndReservedNamesGoAfterExactly7Days()
    {
        var week = TimeSpan.FromDays(7);
        var (old, young) = (AccountOf(week), AccountOf(week - Moment));
        var (first, second) = (AccountOf(week * 9, confirmed: true), AccountOf(week * 9, confirmed: true));
        await SaveAsync(old, young, first, second, ReservedBy(first, week), ReservedBy(second, week - Moment));

        await CleanAsync();

        Assert.False(await ExistsAsync<Account>(old.Id));
        Assert.True(await ExistsAsync<Account>(young.Id));
        Assert.False(await ExistsAsync<ReservedName>(first.Id));
        Assert.True(await ExistsAsync<ReservedName>(second.Id));
        Assert.True(await ExistsAsync<Account>(first.Id));
    }

    [Fact]
    public async Task ARecordOutlivesItsAccountAndGoesAfter90Days()
    {
        var account = AccountOf(TimeSpan.FromDays(7));
        var ofAccount = RecordOf(account, TimeSpan.FromDays(7));
        var old = RecordOf(null, TimeSpan.FromDays(90));
        var young = RecordOf(null, TimeSpan.FromDays(90) - Moment);
        await SaveAsync(account, LinkOf(account, TimeSpan.Zero), ofAccount, old, young);

        await CleanAsync();

        await using var data = database.Open();
        Assert.Null((await data.SecurityRecords.SingleAsync(one => one.Id == ofAccount.Id, Cancel)).AccountId);
        Assert.False(await ExistsAsync<SecurityRecord>(old.Id));
        Assert.True(await ExistsAsync<SecurityRecord>(young.Id));
    }

    [Fact]
    public async Task ALinkGoes7DaysAfterItExpired()
    {
        var account = AccountOf(TimeSpan.Zero);
        var old = LinkOf(account, TimeSpan.FromDays(7));
        var young = LinkOf(account, TimeSpan.FromDays(7) - Moment);
        await SaveAsync(account, old, young);

        await CleanAsync();

        Assert.False(await ExistsAsync<EmailLink>(old.Id));
        Assert.True(await ExistsAsync<EmailLink>(young.Id));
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
}
