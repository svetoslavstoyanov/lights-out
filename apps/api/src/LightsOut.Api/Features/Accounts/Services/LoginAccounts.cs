using LightsOut.Api.Features.Accounts.Contracts;
using LightsOut.Api.Features.Accounts.Repositories;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>Shows other features only what a login needs.</summary>
public sealed class LoginAccounts(IAccountRepository accounts) : ILoginAccounts
{
    public async Task<LoginAccount?> FindAsync(string email) => ToLoginAccount(await accounts.FindAsync(email));

    public async Task<LoginAccount?> LockAsync(string email) => ToLoginAccount(await accounts.LockAsync(email));

    public Task KeepAsync(Guid accountId) => accounts.KeepAsync(accountId);

    public Task SetPasswordHashAsync(Guid accountId, string passwordHash) =>
        accounts.SetPasswordHashAsync(accountId, passwordHash);

    private static LoginAccount? ToLoginAccount(AccountState? account) =>
        account is null ? null : new(account.Id, account.PasswordHash, account.EmailConfirmed);
}
