using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Tests.Features.Accounts.Repositories;

[Trait("Needs", "Docker")]
public sealed class AccountLockTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheLockByIdReadsTheAccountAsItIsNowAndFindsNoneAfterItsDeletion()
    {
        var account = TestDatabase.NewAccount();
        await using var data = database.Open();
        data.Users.Add(account);
        await data.SaveChangesAsync(Cancel);
        await using var other = database.Open();
        await other.Users.Where(one => one.Id == account.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.PasswordHash, "a newer hash"), Cancel);

        var locked = await data.LockAccountByIdAsync(account.Id, Cancel);

        Assert.Equal("a newer hash", locked?.PasswordHash);

        await other.Users.Where(one => one.Id == account.Id).ExecuteDeleteAsync(Cancel);

        Assert.Null(await data.LockAccountByIdAsync(account.Id, Cancel));
    }
}
