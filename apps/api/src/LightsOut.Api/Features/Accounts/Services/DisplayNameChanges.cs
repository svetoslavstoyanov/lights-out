using System.Net;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Requests;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>Changes the display name of a logged-in player.</summary>
public sealed class DisplayNameChanges(AppDbContext database, IDisplayNameRepository names, ISecurityRecorder recorder)
{
    /// <summary>
    /// Returns null if the account has the name now, and otherwise the reason. The name it already has
    /// is accepted, and then nothing is saved or recorded.
    /// </summary>
    public async Task<ProblemHttpResult?> ChangeAsync(Guid accountId, string displayName, IPAddress visitor)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        // The name first, as in a sign-up.
        var name = await names.LockAsync(displayName);
        var account = await database.LockAccountByIdAsync(accountId);
        if (account is null)
        {
            // It was deleted after its session was found.
            return ApiErrors.Problem(StatusCodes.Status401Unauthorized, "not_logged_in");
        }

        if (account.UserName == displayName)
        {
            return null;
        }

        if (await names.IsTakenAsync(name, accountId, accountId))
        {
            return ApiErrors.InvalidFields((nameof(ChangeDisplayNameRequest.DisplayName), "taken"));
        }

        await database.Users.Where(one => one.Id == accountId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(one => one.UserName, displayName)
                .SetProperty(one => one.NormalizedUserName, name));
        // It would still hold the name after the next change.
        await database.ReservedNames.Where(one => one.AccountId == accountId && one.NormalizedName == name)
            .ExecuteDeleteAsync();
        recorder.Add(SecurityRecordType.DisplayNameChanged, visitor, accountId);
        await database.SaveChangesAsync();
        await transaction.CommitAsync();
        return null;
    }
}
