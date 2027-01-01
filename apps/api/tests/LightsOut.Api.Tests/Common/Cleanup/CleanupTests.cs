using System.Net;
using LightsOut.Api.Accounts;
using LightsOut.Api.Common.Cleanup;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Sessions;
using LightsOut.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LightsOut.Api.Tests.Common.Cleanup;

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

    private Task CleanAsync() => new CleanupService(Databases, _clock, NullLogger<CleanupService>.Instance).DeleteOldAsync(Cancel);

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

    private Session SessionOf(Account account, bool stayLoggedIn, TimeSpan idle) => new()
    {
        KeyHash = Guid.NewGuid().ToByteArray(),
        AccountId = account.Id,
        StayLoggedIn = stayLoggedIn,
        StartedAt = Now - TimeSpan.FromDays(100),
        LastActivityAt = Now - idle,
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

    // The rows have no account, as after a deletion.
    [Fact]
    public async Task ADeletedAccountIsListedForExactly30Days()
    {
        var month = TimeSpan.FromDays(30);
        var old = new DeletedAccount { AccountId = Guid.NewGuid(), DeletedAt = Now - month };
        var young = new DeletedAccount { AccountId = Guid.NewGuid(), DeletedAt = Now - month + Moment };
        await SaveAsync(old, young);

        await CleanAsync();

        Assert.False(await ExistsAsync<DeletedAccount>(old.AccountId));
        Assert.True(await ExistsAsync<DeletedAccount>(young.AccountId));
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

    // The same limits as for a request with the session.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 14)]
    public async Task ASessionGoesAfterExactlyItsTimeWithoutActivity(bool stayLoggedIn, int days)
    {
        var account = AccountOf(TimeSpan.Zero, confirmed: true);
        var ended = SessionOf(account, stayLoggedIn, TimeSpan.FromDays(days));
        var valid = SessionOf(account, stayLoggedIn, TimeSpan.FromDays(days) - Moment);
        await SaveAsync(account, ended, valid);

        await CleanAsync();

        Assert.False(await ExistsAsync<Session>(ended.KeyHash));
        Assert.True(await ExistsAsync<Session>(valid.KeyHash));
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

    // At the same moment as something else

    /// <summary>Starts a run while a change of another request is not saved yet, and saves it once the run waits.</summary>
    private async Task CleanDuringAsync(Func<AppDbContext, Task> change, Func<AppDbContext, Task>? next = null)
    {
        await using var data = database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await change(data);
        var cleaning = CleanAsync();
        for (var time = 0; next is null && !await database.OneWaitsAsync(); time++)
        {
            Assert.True(time < 400, "The cleanup does not wait");
            await Task.Delay(50, Cancel);
        }

        if (next is not null)
        {
            // Long enough for a run that would take the rows of the next change first.
            await Task.WhenAny(cleaning, Task.Delay(500, Cancel));
            await next(data);
        }

        await transaction.CommitAsync(Cancel);
        await cleaning;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAccountStaysThatIsConfirmedOrSignsUpAgainMeanwhile(bool confirms)
    {
        var account = AccountOf(TimeSpan.FromDays(8));
        await SaveAsync(account);

        await CleanDuringAsync(async data =>
        {
            await data.LockAccountAsync(account.NormalizedEmail!, Cancel);
            await data.Users.Where(one => one.Id == account.Id).ExecuteUpdateAsync(
                set => set.SetProperty(one => one.EmailConfirmed, confirms).SetProperty(one => one.SignedUpAt, confirms ? account.SignedUpAt : Now),
                Cancel);
        });

        Assert.True(await ExistsAsync<Account>(account.Id));
    }

    [Fact]
    public async Task ANameStaysThatIsReservedAgainMeanwhile()
    {
        var account = AccountOf(TimeSpan.FromDays(8), confirmed: true);
        await SaveAsync(account, ReservedBy(account, TimeSpan.FromDays(8)));

        // As SignUps does it.
        await CleanDuringAsync(async data =>
        {
            await data.ReservedNames.Where(one => one.AccountId == account.Id).ExecuteDeleteAsync(Cancel);
            data.Add(ReservedBy(account, TimeSpan.Zero));
            await data.SaveChangesAsync(Cancel);
        });

        Assert.True(await ExistsAsync<ReservedName>(account.Id));
    }

    [Fact]
    public async Task LoginAttemptsStayWhenAnotherOneIsAddedMeanwhile()
    {
        var row = AttemptsOf(null, Now - TimeSpan.FromMinutes(20));
        await SaveAsync(row);

        await CleanDuringAsync(data => data.LoginAttempts.Where(one => one.EmailHash == row.EmailHash)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.Attempts, new List<DateTimeOffset> { Now }), Cancel));

        Assert.True(await ExistsAsync<LoginAttempts>(row.EmailHash));
    }

    // The limit of the email service saves its record with a connection of its own, while it holds the account.
    [Fact]
    public async Task ARecordOfALockedAccountDoesNotWaitForACleanupThatWaits()
    {
        var account = AccountOf(TimeSpan.FromDays(8));
        await SaveAsync(account);
        await using var data = database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.LockAccountAsync(account.NormalizedEmail!, Cancel);
        var cleaning = CleanAsync();
        while (!await database.OneWaitsAsync())
        {
            await Task.Delay(50, Cancel);
        }

        await SaveAsync(RecordOf(account, TimeSpan.Zero)).WaitAsync(TimeSpan.FromSeconds(10), Cancel);

        await transaction.CommitAsync(Cancel);
        await cleaning;
        Assert.False(await ExistsAsync<Account>(account.Id));
    }

    // A sign-up and a confirmation change all open links of an account. The order of the rows is open.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AChangeOfSeveralLinksAndTheCleanupDoNotWaitForEachOther(bool isInOrder)
    {
        var account = AccountOf(TimeSpan.Zero);
        var (first, second) = (LinkOf(account, TimeSpan.FromDays(8)), LinkOf(account, TimeSpan.FromDays(8)));
        await SaveAsync(account, first);
        await SaveAsync(second);
        var (early, late) = isInOrder ? (first, second) : (second, first);
        Task ReplaceAsync(AppDbContext data, EmailLink link) => data.EmailLinks.Where(one => one.Id == link.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.ReplacedAt, Now), Cancel);

        await CleanDuringAsync(data => ReplaceAsync(data, early), data => ReplaceAsync(data, late));
        await CleanAsync();

        Assert.False(await ExistsAsync<EmailLink>(first.Id));
        Assert.False(await ExistsAsync<EmailLink>(second.Id));
    }

    // A password reset deletes all sessions of an account. The order of the rows is open.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeletionOfSeveralSessionsAndTheCleanupDoNotWaitForEachOther(bool isInOrder)
    {
        var account = AccountOf(TimeSpan.Zero, confirmed: true);
        var (first, second) = (SessionOf(account, false, TimeSpan.FromDays(2)), SessionOf(account, false, TimeSpan.FromDays(2)));
        await SaveAsync(account, first);
        await SaveAsync(second);
        var (early, late) = isInOrder ? (first, second) : (second, first);
        Task DeleteAsync(AppDbContext data, Session session) =>
            data.Sessions.Where(one => one.KeyHash == session.KeyHash).ExecuteDeleteAsync(Cancel);

        await CleanDuringAsync(data => DeleteAsync(data, early), data => DeleteAsync(data, late));

        Assert.False(await ExistsAsync<Session>(first.KeyHash));
        Assert.False(await ExistsAsync<Session>(second.KeyHash));
    }

    // The deletion of an account changes all its records. The order of the rows is open.
    [Fact]
    public async Task ARecordThatIsLockedWaitsForTheNextRunAndNotTheCleanup()
    {
        var account = AccountOf(TimeSpan.FromDays(100), confirmed: true);
        var (locked, free) = (RecordOf(account, TimeSpan.FromDays(91)), RecordOf(null, TimeSpan.FromDays(91)));
        await SaveAsync(account, locked, free);
        await using var data = database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.Users.Where(one => one.Id == account.Id).ExecuteDeleteAsync(Cancel);

        await CleanAsync().WaitAsync(TimeSpan.FromSeconds(10), Cancel);

        Assert.True(await ExistsAsync<SecurityRecord>(locked.Id));
        Assert.False(await ExistsAsync<SecurityRecord>(free.Id));

        await transaction.CommitAsync(Cancel);
        await CleanAsync();

        Assert.False(await ExistsAsync<SecurityRecord>(locked.Id));
    }

    [Fact]
    public async Task ASessionStaysThatIsActiveMeanwhile()
    {
        var account = AccountOf(TimeSpan.Zero, confirmed: true);
        var session = SessionOf(account, false, TimeSpan.FromDays(1));
        await SaveAsync(account, session);

        // A request that began just before the end of the session, and is a little late.
        await CleanDuringAsync(
            data => data.Sessions.Where(one => one.KeyHash == session.KeyHash)
                .ExecuteUpdateAsync(set => set.SetProperty(one => one.LastActivityAt, Now - Moment), Cancel),
            _ => Task.CompletedTask);

        Assert.True(await ExistsAsync<Session>(session.KeyHash));
    }

    [Fact]
    public async Task AFailureNeverDeletesOnlyTheNamesOrOnlyTheAccounts()
    {
        var old = AccountOf(TimeSpan.FromDays(8));
        var owner = AccountOf(TimeSpan.FromDays(8), confirmed: true);
        await SaveAsync(old, owner, ReservedBy(owner, TimeSpan.FromDays(8)));
        await using var data = database.Open();
        foreach (var table in new[] { "Accounts", "ReservedNames" })
        {
            var refuse = $"""
                CREATE FUNCTION refuse() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE 'refused'; END $$;
                CREATE TRIGGER refuse BEFORE DELETE ON "{table}" FOR EACH STATEMENT EXECUTE FUNCTION refuse();
                """;
            await data.Database.ExecuteSqlRawAsync(refuse, Cancel);
            try
            {
                await Assert.ThrowsAsync<Npgsql.PostgresException>(CleanAsync);
            }
            finally
            {
                await data.Database.ExecuteSqlRawAsync("DROP FUNCTION refuse CASCADE", Cancel);
            }

            Assert.True(await ExistsAsync<Account>(old.Id));
            Assert.True(await ExistsAsync<ReservedName>(owner.Id));
        }
    }

    [Fact]
    public async Task SeveralRunsAtTheSameMomentDoNotFail()
    {
        for (var round = 0; round < 5; round++)
        {
            var rows = Enumerable.Range(0, 200).SelectMany(number =>
            {
                var account = AccountOf(TimeSpan.FromDays(8), confirmed: number % 2 == 0);
                return new object[]
                {
                    account,
                    LinkOf(account, TimeSpan.FromDays(8)),
                    LinkOf(account, TimeSpan.FromDays(8)),
                    SessionOf(account, false, TimeSpan.FromDays(8)),
                    RecordOf(account, TimeSpan.FromDays(100)),
                    AttemptsOf(null),
                };
            }).ToArray();
            await SaveAsync(rows);

            await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CleanAsync()));

            await using var data = database.Open();
            Assert.False(await data.Users.AnyAsync(one => !one.EmailConfirmed && one.SignedUpAt <= Now - TimeSpan.FromDays(7), Cancel));
        }
    }
}
