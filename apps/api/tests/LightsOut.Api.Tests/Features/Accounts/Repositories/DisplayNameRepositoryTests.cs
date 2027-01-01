using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Identity;

namespace LightsOut.Api.Tests.Features.Accounts.Repositories;

[Trait("Needs", "Docker")]
public sealed class DisplayNameRepositoryTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static DisplayNameRepository Names(AppDbContext data) => new(data, new UpperInvariantLookupNormalizer());

    /// <summary>Asks as a caller would: it locks the name first.</summary>
    private async Task<bool> IsTakenAsync(string name)
    {
        await using var data = database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        var names = Names(data);
        return await names.IsTakenAsync(await names.LockAsync(name), null, null);
    }

    [Fact]
    public async Task ASecondCallerWithTheSameNameWaitsAndThenFindsItTaken()
    {
        var account = TestDatabase.NewAccount();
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
