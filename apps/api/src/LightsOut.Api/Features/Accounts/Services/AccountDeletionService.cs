using System.Net;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Repositories;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Features.Accounts.Services;

public sealed class AccountDeletionService(
    ICurrentPassword currentPassword,
    IAccountRepository accounts,
    IAccountEmails emails,
    ISecurityRecorder recorder,
    TimeProvider time) : IAccountDeletionService
{
    public async Task<ProblemHttpResult?> DeleteAsync(Guid accountId, string password, IPAddress visitor)
    {
        AccountState? deleted = null;
        var refusal = await currentPassword.ConfirmAsync(accountId, password, visitor, async account =>
        {
            await accounts.DeleteAsync(accountId, time.GetUtcNow());
            recorder.Add(SecurityRecordType.AccountDeleted, visitor);
            deleted = account;
            return null;
        });
        if (refusal is null)
        {
            // Only now, so that a deletion that was not saved sends nothing.
            emails.AddAccountDeleted(deleted!.Email, deleted.Language);
        }

        return refusal;
    }
}
