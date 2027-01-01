using System.Net;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>Deletes the account of a logged-in player.</summary>
public sealed class AccountDeletions(
    AppDbContext database,
    CurrentPassword currentPassword,
    IAccountEmails emails,
    ISecurityRecorder recorder,
    TimeProvider time)
{
    /// <summary>
    /// Returns null if the account is deleted, and otherwise the reason. It does not stop when the
    /// browser hangs up.
    /// </summary>
    public async Task<ProblemHttpResult?> DeleteAsync(Guid accountId, string password, IPAddress visitor)
    {
        Account? deleted = null;
        var refusal = await currentPassword.ConfirmAsync(accountId, password, visitor, async account =>
        {
            // The database deletes everything that belongs to the account with it, and empties the
            // account in its records.
            await database.Users.Where(one => one.Id == accountId).ExecuteDeleteAsync();
            database.DeletedAccounts.Add(new DeletedAccount { AccountId = accountId, DeletedAt = time.GetUtcNow() });
            recorder.Add(SecurityRecordType.AccountDeleted, visitor);
            deleted = account;
            return null;
        });
        if (refusal is null)
        {
            // Only now, so that a deletion that was not saved sends nothing.
            emails.AddAccountDeleted(deleted!.Email!, deleted.Language);
        }

        return refusal;
    }
}
