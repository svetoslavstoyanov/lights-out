using LightsOut.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Data;

[Trait("Needs", "Docker")]
public class TransactionsTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyACommitKeepsWhatTheRequestAddedAndChanged(bool commits)
    {
        var changed = TestDatabase.NewAccount();
        var added = TestDatabase.NewAccount();
        await using (var data = database.Open())
        {
            data.Users.Add(changed);
            await data.SaveChangesAsync(Cancel);
        }

        await using (var scope = database.Services.CreateAsyncScope())
        {
            // The one that the repositories of the same request use.
            var data = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await using var transaction = await scope.ServiceProvider.GetRequiredService<ITransactions>().BeginAsync(TestContext.Current.CancellationToken);
            await data.Users.Where(one => one.Id == changed.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(one => one.Language, "changed"), Cancel);
            data.Users.Add(added);
            if (commits)
            {
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
            }
        }

        await using var after = database.Open();
        Assert.Equal(commits, await after.Users.AnyAsync(one => one.Id == added.Id, Cancel));
        Assert.Equal(commits ? "changed" : "en", (await after.Users.SingleAsync(one => one.Id == changed.Id, Cancel)).Language);
    }
}
