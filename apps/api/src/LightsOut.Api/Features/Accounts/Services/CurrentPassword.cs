using System.Net;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Sessions.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace LightsOut.Api.Features.Accounts.Services;

public sealed class CurrentPassword(
    ITransactions transactions, IAccountRepository accounts, ILoginLock logins, Argon2idHasher hasher) : ICurrentPassword
{
    public async Task<ProblemHttpResult?> ConfirmAsync(
        Guid accountId, string password, IPAddress visitor, Func<AccountState, Task<ProblemHttpResult?>> work)
    {
        if (await accounts.FindAsync(accountId) is not { NormalizedEmail: var email })
        {
            return NotLoggedIn();
        }

        if (await logins.TryStartAsync(email) is { } wait)
        {
            return ApiErrors.TooManyRequests("login_locked", wait);
        }

        // Again and again only while others change the hash. A new password then fails the check.
        while (await accounts.FindAsync(accountId) is { } account)
        {
            // It takes long, so nothing in the database is locked meanwhile.
            if (await hasher.VerifyAsync(account.PasswordHash, password) == PasswordVerificationResult.Failed)
            {
                await logins.FailAsync(email, visitor);
                if (await accounts.FindAsync(accountId) is null)
                {
                    break;
                }

                return ApiErrors.Problem(StatusCodes.Status400BadRequest, "wrong_password");
            }

            await using var transaction = await transactions.BeginAsync();
            var current = await accounts.LockForChangeAsync(accountId);
            if (current is null || current.PasswordHash != account.PasswordHash)
            {
                continue;
            }

            await logins.ForgetAsync(email);
            if (await work(current) is { } refusal)
            {
                return refusal;
            }

            await transaction.CommitAsync();
            return null;
        }

        // The account was deleted, perhaps before the attempt was counted, so nothing else would remove
        // it. If someone has signed up with the address since, their failed attempts are forgotten too.
        await logins.ForgetAsync(email);
        return NotLoggedIn();
    }

    private static ProblemHttpResult NotLoggedIn() =>
        ApiErrors.Problem(StatusCodes.Status401Unauthorized, "not_logged_in");
}
