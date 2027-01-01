using System.Net;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Requests;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Features.Accounts.Services;

public sealed class DisplayNameChangeService(
    ITransactions transactions,
    IDisplayNameRepository names,
    IAccountRepository accounts,
    ISecurityRecorder recorder) : IDisplayNameChangeService
{
    public async Task<ProblemHttpResult?> ChangeAsync(Guid accountId, string displayName, IPAddress visitor)
    {
        await using var transaction = await transactions.BeginAsync();
        // The name first, as in a sign-up.
        var name = await names.LockAsync(displayName);
        var account = await accounts.LockForChangeAsync(accountId);
        if (account is null)
        {
            // It was deleted after its session was found.
            return ApiErrors.Problem(StatusCodes.Status401Unauthorized, "not_logged_in");
        }

        if (account.DisplayName == displayName)
        {
            return null;
        }

        if (await names.IsTakenAsync(name, accountId, accountId))
        {
            return ApiErrors.InvalidFields((nameof(ChangeDisplayNameRequest.DisplayName), "taken"));
        }

        await accounts.SetDisplayNameAsync(accountId, displayName, name);
        // It would still hold the name after the next change.
        await names.ReleaseAsync(accountId, name);
        recorder.Add(SecurityRecordType.DisplayNameChanged, visitor, accountId);
        await transaction.CommitAsync();
        return null;
    }
}
