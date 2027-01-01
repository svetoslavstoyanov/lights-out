using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Services;
using LightsOut.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Tests.Features.Accounts.Services;

/// <summary>How links are kept and used up. The emails with them are in AccountEmailsTests.</summary>
[Trait("Needs", "Docker")]
public class EmailLinkServiceTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private readonly StoppedClock _clock = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task<Account> SaveAccountAsync()
    {
        var account = TestDatabase.NewAccount();
        await using var data = database.Open();
        data.Users.Add(account);
        await data.SaveChangesAsync(Cancel);
        return account;
    }

    private async Task<NewEmailLink> AddAsync(Account account, EmailLinkPurpose purpose = EmailLinkPurpose.ConfirmEmail)
    {
        await using var data = database.Open();
        return await TestLinks.In(data, _clock).AddAsync(account.Id, purpose, Cancel);
    }

    private async Task<EmailLinkState> StateAsync(NewEmailLink link, EmailLinkPurpose purpose = EmailLinkPurpose.ConfirmEmail)
    {
        await using var data = database.Open();
        return (await TestLinks.In(data, _clock).FindAsync(link.Token, purpose)).State;
    }

    /// <summary>Uses a link as an endpoint does: the account is locked first, and all is one transaction.</summary>
    private async Task<bool> UseAsync(Account account, NewEmailLink link)
    {
        await using var data = database.Open();
        var found = (await TestLinks.In(data, _clock).FindAsync(link.Token, EmailLinkPurpose.ConfirmEmail)).Link!;
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.LockAccountAsync(account.NormalizedEmail!, Cancel);
        var used = await TestLinks.In(data, _clock).TryUseAsync(found);
        await transaction.CommitAsync(Cancel);
        return used;
    }

    [Fact]
    public async Task TheDatabaseHasOnlyTheHashOfAToken()
    {
        var account = await SaveAccountAsync();
        var (first, second) = (await AddAsync(account), await AddAsync(account));

        Assert.Matches("^[0-9a-f]{64}$", first.Token);
        Assert.NotEqual(first.Token, second.Token);
        await using var data = database.Open();
        var stored = await data.EmailLinks.SingleAsync(one => one.Id == first.Id, Cancel);
        Assert.Equal(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(first.Token)), stored.TokenHash);
    }

    // Two links are open while the email with the newer one is on its way.
    [Fact]
    public async Task UsingOneLinkUsesUpTheOthersOfItsPurpose()
    {
        var account = await SaveAccountAsync();
        var reset = await AddAsync(account, EmailLinkPurpose.ResetPassword);
        var (older, newer) = (await AddAsync(account), await AddAsync(account));

        Assert.True(await UseAsync(account, older));

        Assert.False(await UseAsync(account, newer));
        Assert.Equal(EmailLinkState.Used, await StateAsync(newer));
        Assert.Equal(EmailLinkState.Valid, await StateAsync(reset, EmailLinkPurpose.ResetPassword));
    }
}
