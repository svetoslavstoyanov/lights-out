using System.Net;
using System.Security.Cryptography;
using LightsOut.Api.Accounts;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Sessions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LightsOut.Api.Tests.Data;

/// <summary>The tables around the accounts: reserved names, sessions, email links, login attempts and security records.</summary>
[Trait("Needs", "Docker")]
public class AccountDataTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DeletingAnAccountDeletesItsLinksAndKeepsItsRecordsWithoutIt()
    {
        await using var data = database.Open();
        var account = await SaveAccountAsync(data);
        var link = NewLink(account, EmailLinkPurpose.ConfirmEmail);
        var record = NewRecord(account, SecurityRecordType.SignedUp);
        data.AddRange(link, record);
        await data.SaveChangesAsync(Cancel);

        await data.Users.Where(one => one.Id == account).ExecuteDeleteAsync(Cancel);

        Assert.False(await data.EmailLinks.AnyAsync(one => one.Id == link.Id, Cancel));
        var kept = await data.SecurityRecords.AsNoTracking().SingleAsync(one => one.Id == record.Id, Cancel);
        Assert.Null(kept.AccountId);
        Assert.Equal((SecurityRecordType.SignedUp, Now, record.IpAddress), (kept.Type, kept.At, kept.IpAddress));
    }

    [Fact]
    public async Task DeletingAnAccountDeletesItsSessionsAndNoOthers()
    {
        await using var data = database.Open();
        var (first, second) = (NewSession(await SaveAccountAsync(data)), NewSession(await SaveAccountAsync(data)));
        data.AddRange(first, NewSession(first.AccountId), second);
        await data.SaveChangesAsync(Cancel);

        await data.Users.Where(one => one.Id == first.AccountId).ExecuteDeleteAsync(Cancel);

        var kept = await data.Sessions.AsNoTracking()
            .SingleAsync(one => one.AccountId == first.AccountId || one.AccountId == second.AccountId, Cancel);
        Assert.Equal(second.KeyHash, kept.KeyHash);
        Assert.Equal((true, Now, Now.AddMinutes(5)), (kept.StayLoggedIn, kept.StartedAt, kept.LastActivityAt));
    }

    [Fact]
    public async Task AReservedNameBelongsToOneAccountAndGoesWithIt()
    {
        await using var data = database.Open();
        var first = await SaveAccountAsync(data);
        var second = await SaveAccountAsync(data);
        data.ReservedNames.Add(new ReservedName { AccountId = first, NormalizedName = "HELD", ReservedAt = Now });
        await data.SaveChangesAsync(Cancel);

        data.ReservedNames.Add(new ReservedName { AccountId = second, NormalizedName = "HELD", ReservedAt = Now });
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => data.SaveChangesAsync(Cancel));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(failure.InnerException).SqlState);

        await data.Users.Where(one => one.Id == first).ExecuteDeleteAsync(Cancel);
        Assert.False(await data.ReservedNames.AnyAsync(one => one.NormalizedName == "HELD", Cancel));
    }

    [Fact]
    public async Task TheDatabaseRefusesASecondLinkWithTheSameToken()
    {
        await using var data = database.Open();
        var account = await SaveAccountAsync(data);
        var first = NewLink(account, EmailLinkPurpose.ConfirmEmail);
        var second = NewLink(account, EmailLinkPurpose.ConfirmEmail);
        second.TokenHash = first.TokenHash;
        data.AddRange(first, second);

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => data.SaveChangesAsync(Cancel));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(failure.InnerException).SqlState);
    }

    [Fact]
    public async Task PurposesAreStoredWithTheNamesOfTheDataModel()
    {
        await using var data = database.Open();
        var account = await SaveAccountAsync(data);
        var purposes = Enum.GetValues<EmailLinkPurpose>();
        data.AddRange(purposes.Select(purpose => NewLink(account, purpose)));
        await data.SaveChangesAsync(Cancel);

        var stored = await data.Database
            .SqlQuery<string>($"""SELECT "Purpose" AS "Value" FROM "EmailLinks" WHERE "AccountId" = {account}""")
            .ToListAsync(Cancel);
        var read = await data.EmailLinks.Where(link => link.AccountId == account).Select(link => link.Purpose).ToListAsync(Cancel);

        Assert.Equal(["confirmEmail", "resetPassword"], stored.Order(StringComparer.Ordinal));
        Assert.Equal(purposes, read.Order());
    }

    [Fact]
    public async Task TypesOfRecordsAreStoredWithTheNamesOfTheDataModel()
    {
        await using var data = database.Open();
        var account = await SaveAccountAsync(data);
        var types = Enum.GetValues<SecurityRecordType>();
        data.AddRange(types.Select(type => NewRecord(account, type)));
        await data.SaveChangesAsync(Cancel);

        var stored = await data.Database
            .SqlQuery<string>($"""SELECT "Type" AS "Value" FROM "SecurityRecords" WHERE "AccountId" = {account}""")
            .ToListAsync(Cancel);
        var read = await data.SecurityRecords.Where(record => record.AccountId == account).Select(record => record.Type).ToListAsync(Cancel);

        Assert.Equal(
            [
                "accountDeleted", "displayNameChanged", "emailConfirmed", "limitReached", "loggedIn", "loggedOut",
                "loginFailed", "loginLocked", "passwordChanged", "passwordReset", "signedUp",
            ],
            stored.Order(StringComparer.Ordinal));
        Assert.Equal(types, read.Order());
    }

    [Fact]
    public async Task LoginAttemptsKeepTheirTimesAndNeedNoAccount()
    {
        var emailHash = SHA256.HashData("NOBODY@EXAMPLE.COM"u8);
        await using (var data = database.Open())
        {
            data.LoginAttempts.Add(new LoginAttempts { EmailHash = emailHash, Attempts = [Now] });
            await data.SaveChangesAsync(Cancel);
        }

        await using (var data = database.Open())
        {
            var attempts = await data.LoginAttempts.SingleAsync(one => one.EmailHash == emailHash, Cancel);
            attempts.Attempts.Add(Now.AddMinutes(1));
            attempts.LockedUntil = Now.AddMinutes(15);
            await data.SaveChangesAsync(Cancel);
        }

        await using var after = database.Open();
        var stored = await after.LoginAttempts.SingleAsync(one => one.EmailHash == emailHash, Cancel);
        Assert.Equal([Now, Now.AddMinutes(1)], stored.Attempts);
        Assert.Equal(Now.AddMinutes(15), stored.LockedUntil);
    }

    private static async Task<Guid> SaveAccountAsync(AppDbContext data)
    {
        var account = TestDatabase.NewAccount();
        data.Users.Add(account);
        await data.SaveChangesAsync(Cancel);
        return account.Id;
    }

    private static EmailLink NewLink(Guid account, EmailLinkPurpose purpose) => new()
    {
        AccountId = account,
        Purpose = purpose,
        TokenHash = RandomNumberGenerator.GetBytes(32),
        CreatedAt = Now,
        ExpiresAt = Now.AddHours(24),
    };

    private static Session NewSession(Guid account) => new()
    {
        KeyHash = RandomNumberGenerator.GetBytes(32),
        AccountId = account,
        StayLoggedIn = true,
        StartedAt = Now,
        LastActivityAt = Now.AddMinutes(5),
    };

    private static SecurityRecord NewRecord(Guid account, SecurityRecordType type) => new()
    {
        Type = type,
        At = Now,
        IpAddress = IPAddress.Parse("2001:db8::1"),
        AccountId = account,
    };
}
