using LightsOut.Api.Accounts;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LightsOut.Api.Tests.Accounts;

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

    [Theory]
    [InlineData("Late_Braker-7", true)]
    [InlineData("Late Braker", false)]
    [InlineData("late.braker", false)]
    [InlineData("late@braker", false)]
    [InlineData("late+braker", false)]
    [InlineData("làte", false)]
    public async Task IdentityAllowsOnlyTheCharactersOfADisplayName(string name, bool allowed)
    {
        var result = await CreateAsync(TestDatabase.NewAccount(name));

        Assert.Equal(allowed ? [] : ["InvalidUserName"], result.Errors.Select(error => error.Code));
    }

    [Fact]
    public async Task IdentityRefusesASecondAddressInOtherUpperAndLowerCase()
    {
        await CreateAsync(TestDatabase.NewAccount(email: "Apex@example.com"));

        var result = await CreateAsync(TestDatabase.NewAccount(email: "aPEX@example.com"));

        Assert.Equal(["DuplicateEmail"], result.Errors.Select(error => error.Code));
    }

    private async Task<IdentityResult> CreateAsync(Account account)
    {
        await using var scope = database.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<Account>>().CreateAsync(account);
    }

    // Without Identity, whose own checks would come first.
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
