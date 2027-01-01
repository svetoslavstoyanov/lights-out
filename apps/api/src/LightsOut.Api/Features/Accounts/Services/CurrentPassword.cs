using System.Net;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Sessions.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>
/// Asks a logged-in player for their password before a change that matters. It counts as a login
/// attempt for the address of the account.
/// </summary>
public sealed class CurrentPassword(AppDbContext database, ILoginLock logins, Argon2idHasher hasher)
{
    /// <summary>
    /// Does <paramref name="work"/> if the password is right, and returns null. Otherwise it returns the
    /// reason, and nothing has changed except the counted attempt.
    /// The work gets the account as it is now and uses the same database context, in a transaction that
    /// is saved and committed after it. If it returns a reason or throws, all of it is undone. It
    /// holds the lock of the account, so it must not hash a password, nor wait for a security record
    /// with a connection of its own, which would wait for this lock forever.
    /// </summary>
    public async Task<ProblemHttpResult?> ConfirmAsync(
        Guid accountId, string password, IPAddress visitor, Func<Account, Task<ProblemHttpResult?>> work)
    {
        if (await FindAsync(accountId) is not { NormalizedEmail: { } email })
        {
            return NotLoggedIn();
        }

        if (await logins.TryStartAsync(email) is { } wait)
        {
            return ApiErrors.TooManyRequests("login_locked", wait);
        }

        // Again and again only while others change the hash. A new password then fails the check.
        while (await FindAsync(accountId) is { } account)
        {
            // It takes long, so nothing in the database is locked meanwhile.
            if (await hasher.VerifyAsync(account.PasswordHash!, password) == PasswordVerificationResult.Failed)
            {
                await logins.FailAsync(email, visitor);
                if (await FindAsync(accountId) is null)
                {
                    break;
                }

                return ApiErrors.Problem(StatusCodes.Status400BadRequest, "wrong_password");
            }

            await using var transaction = await database.Database.BeginTransactionAsync();
            var current = await database.LockAccountByIdAsync(accountId);
            if (current is null || current.PasswordHash != account.PasswordHash)
            {
                continue;
            }

            await logins.ForgetAsync(email);
            if (await work(current) is { } refusal)
            {
                return refusal;
            }

            await database.SaveChangesAsync();
            await transaction.CommitAsync();
            return null;
        }

        // The account was deleted, perhaps before the attempt was counted, so nothing else would remove
        // it. If someone has signed up with the address since, their failed attempts are forgotten too.
        await logins.ForgetAsync(email);
        return NotLoggedIn();
    }

    private Task<Account?> FindAsync(Guid accountId) =>
        database.Users.AsNoTracking().SingleOrDefaultAsync(one => one.Id == accountId);

    private static ProblemHttpResult NotLoggedIn() =>
        ApiErrors.Problem(StatusCodes.Status401Unauthorized, "not_logged_in");
}
