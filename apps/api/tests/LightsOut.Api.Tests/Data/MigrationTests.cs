using LightsOut.Api.Data;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace LightsOut.Api.Tests.Data;

[Trait("Needs", "Docker")]
public class MigrationTests
{
    [Fact]
    public async Task EveryMigrationAppliesToANewDatabase()
    {
        var stop = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder(TestApi.DatabaseImage).Build();
        await postgres.StartAsync(stop);
        await using var data = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(postgres.GetConnectionString())
                .Options);

        await data.Database.MigrateAsync(stop);

        Assert.NotEmpty(await data.Database.GetAppliedMigrationsAsync(stop));
        Assert.Empty(await data.Database.GetPendingMigrationsAsync(stop));
        Assert.False(data.Database.HasPendingModelChanges());
    }
}
