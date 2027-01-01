using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Services;
using LightsOut.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Tests.Features.Accounts.Services;

/// <summary>How links are kept, found and used up. The emails with them are in AccountEmailsTests.</summary>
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
    private async Task<bool> UseAsync(Account account, NewEmailLink link, EmailLinkPurpose purpose = EmailLinkPurpose.ConfirmEmail, bool withLock = true)
    {
        await using var data = database.Open();
        var found = (await TestLinks.In(data, _clock).FindAsync(link.Token, purpose)).Link!;
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        if (withLock)
        {
            await data.LockAccountAsync(account.NormalizedEmail!, Cancel);
        }

        var used = await TestLinks.In(data, _clock).TryUseAsync(found);
        await transaction.CommitAsync(Cancel);
        return used;
    }

    [Theory]
    [InlineData(EmailLinkPurpose.ConfirmEmail, 24)]
    [InlineData(EmailLinkPurpose.ResetPassword, 1)]
    public async Task ALinkWorksForItsPurposeUntilItsTimeIsOver(EmailLinkPurpose purpose, int hours)
    {
        var account = await SaveAccountAsync();
        var link = await AddAsync(account, purpose);

        Assert.Equal(EmailLinkState.Valid, await StateAsync(link, purpose));
        Assert.Equal(EmailLinkState.Unknown, await StateAsync(link, 1 - purpose));
        _clock.Advance(TimeSpan.FromHours(hours) - TimeSpan.FromSeconds(1));
        Assert.Equal(EmailLinkState.Valid, await StateAsync(link, purpose));
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(EmailLinkState.Expired, await StateAsync(link, purpose));
        Assert.False(await UseAsync(account, link, purpose));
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

    // First used, then replaced, then expired.
    [Theory]
    [InlineData(true, true, EmailLinkState.Used)]
    [InlineData(true, false, EmailLinkState.Used)]
    [InlineData(false, true, EmailLinkState.Replaced)]
    [InlineData(false, false, EmailLinkState.Expired)]
    public async Task OneStateCountsWhenSeveralApply(bool used, bool replaced, EmailLinkState expected)
    {
        await using var data = database.Open();
        var past = _clock.GetUtcNow().AddMinutes(-1);

        Assert.Equal(expected, TestLinks.In(data, _clock).StateOf(
            new(Guid.Empty, Guid.Empty, default, past, used ? past : null, replaced ? past : null)));
    }

    [Theory]
    [InlineData(true)]
    // The lock is for the order of the changes. Without it, a link still works only once.
    [InlineData(false)]
    public async Task OfUsesAtTheSameMomentOnlyOneSucceeds(bool withLock)
    {
        var account = await SaveAccountAsync();
        for (var round = 0; round < 5; round++)
        {
            var link = await AddAsync(account);

            var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => UseAsync(account, link, withLock: withLock)));

            Assert.Single(results, used => used);
            Assert.Equal(EmailLinkState.Used, await StateAsync(link));
        }
    }

    [Fact]
    public async Task AReplacedLinkCannotBeUsedAndANewerOneIsNotReplaced()
    {
        var account = await SaveAccountAsync();
        var reset = await AddAsync(account, EmailLinkPurpose.ResetPassword);
        var older = await AddAsync(account);
        var link = await AddAsync(account);
        // All at the same time of the clock, so the time cannot tell them apart.
        var newer = await AddAsync(account);

        await using (var data = database.Open())
        {
            await TestLinks.In(data, _clock).ReplaceOlderAsync(link);
        }

        Assert.False(await UseAsync(account, older));
        Assert.Equal(EmailLinkState.Replaced, await StateAsync(older));
        Assert.Equal(EmailLinkState.Valid, await StateAsync(link));
        Assert.Equal(EmailLinkState.Valid, await StateAsync(newer));
        Assert.Equal(EmailLinkState.Valid, await StateAsync(reset, EmailLinkPurpose.ResetPassword));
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
