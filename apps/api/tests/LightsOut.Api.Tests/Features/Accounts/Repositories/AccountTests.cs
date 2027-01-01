using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LightsOut.Api.Tests.Features.Accounts.Repositories;

[Trait("Needs", "Docker")]
public class AccountTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheDatabaseRefusesASecondNameInOtherUpperAndLowerCase()
    {
        await SaveAsync(TestDatabase.NewAccount(name: "Late-Braker"));

        var refusal = await RefusalOfAsync(TestDatabase.NewAccount(name: "late-bRAKER"));

        Assert.Equal((PostgresErrorCodes.UniqueViolation, "UserNameIndex"), refusal);
    }

    [Fact]
    public async Task TheDatabaseRefusesASecondAddressInOtherUpperAndLowerCase()
    {
        await SaveAsync(TestDatabase.NewAccount(email: "Late.Braker@example.com"));

        var refusal = await RefusalOfAsync(TestDatabase.NewAccount(email: "late.braker@EXAMPLE.com"));

        Assert.Equal((PostgresErrorCodes.UniqueViolation, "EmailIndex"), refusal);
    }

    private async Task SaveAsync(Account account)
    {
        await using var data = database.Open();
        data.Users.Add(account);
        await data.SaveChangesAsync(Cancel);
    }

    private async Task<(string Code, string? Index)> RefusalOfAsync(Account account)
    {
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(account));
        var reason = Assert.IsType<PostgresException>(failure.InnerException);
        return (reason.SqlState, reason.ConstraintName);
    }
}
