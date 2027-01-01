using System.Net;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Sessions.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>Confirms an email address with a link and the password of the sign-up.</summary>
public sealed class EmailConfirmations(
    AppDbContext database,
    EmailLinks links,
    ILoginLock logins,
    Argon2idHasher hasher,
    ISecurityRecorder recorder)
{
    /// <summary>Returns null if the address is confirmed now, and otherwise the reason.</summary>
    public async Task<ProblemHttpResult?> ConfirmAsync(ConfirmEmailRequest request, IPAddress visitor)
    {
        var link = await EmailLinks.FindAsync(database, request.Token!, EmailLinkPurpose.ConfirmEmail);
        if (links.StateOf(link) is not EmailLinkState.Valid and var state)
        {
            return EmailLinks.DoesNotWork(state);
        }

        var account = await database.Users.AsNoTracking().SingleOrDefaultAsync(one => one.Id == link!.AccountId);
        if (account is null)
        {
            // Deleted since the query before, together with the link.
            return EmailLinks.DoesNotWork(EmailLinkState.Unknown);
        }

        var email = account.NormalizedEmail!;
        if (await logins.TryStartAsync(email) is { } wait)
        {
            return ApiErrors.TooManyRequests("login_locked", wait);
        }

        // It takes long, so nothing in the database is locked meanwhile.
        if (await hasher.VerifyAsync(account.PasswordHash!, request.Password!) == PasswordVerificationResult.Failed)
        {
            await logins.FailAsync(email, visitor);
            return ApiErrors.Problem(StatusCodes.Status400BadRequest, "wrong_password");
        }

        if (await TryUseAsync(link!, account, visitor))
        {
            return null;
        }

        link = await EmailLinks.FindAsync(database, request.Token!, EmailLinkPurpose.ConfirmEmail);
        return EmailLinks.DoesNotWork(links.StateOf(link));
    }

    /// <summary>
    /// Finishes with the right password. It confirms nothing if a new sign-up changed the account, or
    /// if the link stopped working, while the password was checked.
    /// </summary>
    private async Task<bool> TryUseAsync(EmailLink link, Account account, IPAddress visitor)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        var current = await database.LockAccountAsync(account.NormalizedEmail!);
        // Every hash has its own salt, so a new sign-up changes it even with the same password.
        if (current?.PasswordHash != account.PasswordHash)
        {
            return false;
        }

        // The password was right, also if another request has used the link at the same moment.
        await logins.ForgetAsync(account.NormalizedEmail!);
        var used = await links.TryUseAsync(database, link);
        if (used)
        {
            await database.Users.Where(one => one.Id == account.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(one => one.EmailConfirmed, true));
            recorder.Add(SecurityRecordType.EmailConfirmed, visitor, account.Id);
            await database.SaveChangesAsync();
        }

        await transaction.CommitAsync();
        return used;
    }
}
