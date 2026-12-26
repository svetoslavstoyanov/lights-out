using System.Diagnostics;
using System.Net;
using LightsOut.Api.Data;
using LightsOut.Api.Errors;
using LightsOut.Api.Passwords;
using LightsOut.Api.Security;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Accounts;

/// <summary>Confirms an email address with a link and the password of the sign-up.</summary>
public sealed class EmailConfirmations(
    AppDbContext database,
    EmailLinks links,
    LoginLock logins,
    Argon2idHasher hasher,
    SecurityRecorder recorder)
{
    /// <summary>Returns null if the address is confirmed now, and otherwise the reason.</summary>
    public async Task<ProblemHttpResult?> ConfirmAsync(ConfirmEmailRequest request, IPAddress visitor)
    {
        var link = await EmailLinks.FindAsync(database, request.Token!, EmailLinkPurpose.ConfirmEmail);
        if (links.StateOf(link) is not EmailLinkState.Valid and var state)
        {
            return DoesNotWork(state);
        }

        var account = await database.Users.AsNoTracking().SingleOrDefaultAsync(one => one.Id == link!.AccountId);
        if (account is null)
        {
            // Deleted since the query before, together with the link.
            return DoesNotWork(EmailLinkState.Unknown);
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
        return DoesNotWork(links.StateOf(link));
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
        await LoginLock.ForgetAsync(database, account.NormalizedEmail!);
        var used = await links.TryUseAsync(database, link);
        if (used)
        {
            await database.Users.Where(one => one.Id == account.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(one => one.EmailConfirmed, true));
            recorder.Add(database, SecurityRecordType.EmailConfirmed, visitor, account.Id);
            await database.SaveChangesAsync();
        }

        await transaction.CommitAsync();
        return used;
    }

    private static ProblemHttpResult DoesNotWork(EmailLinkState state) =>
        ApiErrors.Problem(StatusCodes.Status400BadRequest, state switch
        {
            EmailLinkState.Unknown => "link_unknown",
            EmailLinkState.Used => "link_used",
            EmailLinkState.Replaced => "link_replaced",
            EmailLinkState.Expired => "link_expired",
            _ => throw new UnreachableException("The link still works"),
        });
}
