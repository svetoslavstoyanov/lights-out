using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Identity;

namespace LightsOut.Api.Tests.Features.Accounts.Repositories;

/// <summary>The database is shared, so each test has names of its own.</summary>
[Trait("Needs", "Docker")]
public sealed class DisplayNameRepositoryTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static DisplayNameRepository Names(AppDbContext data) => new(data, new UpperInvariantLookupNormalizer());

    private static string NewName() => $"Player{Guid.NewGuid():N}"[..20];

    private async Task<Account> SaveAsync(string? reserved = null)
    {
        var account = TestDatabase.NewAccount(NewName());
        account.EmailConfirmed = true;
        await using var data = database.Open();
        data.Users.Add(account);
        if (reserved is not null)
        {
            data.ReservedNames.Add(new ReservedName
            {
                AccountId = account.Id,
                NormalizedName = reserved.ToUpperInvariant(),
                ReservedAt = DateTimeOffset.UtcNow,
            });
        }

        await data.SaveChangesAsync(Cancel);
        return account;
    }

    /// <summary>Asks as a caller would: it locks the name first.</summary>
    private async Task<bool> IsTakenAsync(string name, Guid? holder = null, Guid? reserver = null)
    {
        await using var data = database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        var names = Names(data);
        return await names.IsTakenAsync(await names.LockAsync(name), holder, reserver);
    }

    [Fact]
    public async Task TheNameOfAnAccountIsTakenForEveryoneButThatAccount()
    {
        var account = await SaveAsync();
        var other = await SaveAsync();
        var name = account.UserName!.ToLowerInvariant();

        Assert.True(await IsTakenAsync(name));
        Assert.True(await IsTakenAsync(name, other.Id, other.Id));
        // As for a sign-up with the address of a confirmed account: only its reservation does not count.
        Assert.True(await IsTakenAsync(name, reserver: account.Id));
        Assert.False(await IsTakenAsync(name, account.Id, account.Id));
    }

    [Fact]
    public async Task AReservedNameIsTakenForEveryoneButItsAddress()
    {
        var name = NewName();
        var account = await SaveAsync(reserved: name);
        var other = await SaveAsync();

        Assert.True(await IsTakenAsync(name));
        Assert.True(await IsTakenAsync(name, other.Id, other.Id));
        Assert.False(await IsTakenAsync(name, account.Id, account.Id));
        Assert.False(await IsTakenAsync(name, reserver: account.Id));
        Assert.False(await IsTakenAsync(NewName()));
    }

    [Fact]
    public async Task ASecondCallerWithTheSameNameWaitsAndThenFindsItTaken()
    {
        var account = TestDatabase.NewAccount(NewName());
        await using var first = database.Open();
        await using var transaction = await first.Database.BeginTransactionAsync(Cancel);
        await Names(first).LockAsync(account.UserName!.ToLowerInvariant());

        var second = IsTakenAsync(account.UserName!.ToUpperInvariant());
        while (!await database.OneWaitsAsync())
        {
            Assert.False(second.IsCompleted, "The second caller did not wait.");
            await Task.Delay(10, Cancel);
        }

        first.Users.Add(account);
        await first.SaveChangesAsync(Cancel);
        await transaction.CommitAsync(Cancel);

        Assert.True(await second);
    }
}
