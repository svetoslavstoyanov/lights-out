using LightsOut.Api.Features.Accounts.Repositories;

namespace LightsOut.Api.Features.Accounts.Services;

public sealed class AccountService(IAccountRepository accounts) : IAccountService
{
    public Task<AccountDetails?> FindAsync(Guid accountId) => accounts.FindDetailsAsync(accountId);
}
