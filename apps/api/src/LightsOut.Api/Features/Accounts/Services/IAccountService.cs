namespace LightsOut.Api.Features.Accounts.Services;

public interface IAccountService
{
    /// <summary>What players see of their own account, or null if it is gone.</summary>
    Task<AccountDetails?> FindAsync(Guid accountId);
}
