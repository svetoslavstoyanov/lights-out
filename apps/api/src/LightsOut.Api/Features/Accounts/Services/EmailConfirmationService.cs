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

namespace LightsOut.Api.Features.Accounts.Services;

public sealed class EmailConfirmationService(
    ITransactions transactions,
    IAccountRepository accounts,
    IEmailLinkService links,
    ILoginLock logins,
    Argon2idHasher hasher,
    ISecurityRecorder recorder) : IEmailConfirmationService
{
    public async Task<ProblemHttpResult?> ConfirmAsync(ConfirmEmailRequest request, IPAddress visitor)
    {
        var (link, state) = await links.FindAsync(request.Token!, EmailLinkPurpose.ConfirmEmail);
        if (state is not EmailLinkState.Valid)
        {
            return EmailLinkService.DoesNotWork(state);
        }

        var account = await accounts.FindAsync(link!.AccountId);
        if (account is null)
        {
            // Deleted since the query before, together with the link.
            return EmailLinkService.DoesNotWork(EmailLinkState.Unknown);
        }

        if (await logins.TryStartAsync(account.NormalizedEmail) is { } wait)
        {
            return ApiErrors.TooManyRequests("login_locked", wait);
        }

        // It takes long, so nothing in the database is locked meanwhile.
        if (await hasher.VerifyAsync(account.PasswordHash, request.Password!) == PasswordVerificationResult.Failed)
        {
            await logins.FailAsync(account.NormalizedEmail, visitor);
            return ApiErrors.Problem(StatusCodes.Status400BadRequest, "wrong_password");
        }

        if (await TryUseAsync(link, account, visitor))
        {
            return null;
        }

        (_, state) = await links.FindAsync(request.Token!, EmailLinkPurpose.ConfirmEmail);
        return EmailLinkService.DoesNotWork(state);
    }

    /// <summary>
    /// Finishes with the right password. It confirms nothing if a new sign-up changed the account, or
    /// if the link stopped working, while the password was checked.
    /// </summary>
    private async Task<bool> TryUseAsync(EmailLinkDetails link, AccountState account, IPAddress visitor)
    {
        await using var transaction = await transactions.BeginAsync();
        var current = await accounts.LockAsync(account.NormalizedEmail);
        // Every hash has its own salt, so a new sign-up changes it even with the same password.
        if (current?.PasswordHash != account.PasswordHash)
        {
            return false;
        }

        // The password was right, also if another request has used the link at the same moment.
        await logins.ForgetAsync(account.NormalizedEmail);
        var used = await links.TryUseAsync(link);
        if (used)
        {
            await accounts.ConfirmEmailAsync(account.Id);
            recorder.Add(SecurityRecordType.EmailConfirmed, visitor, account.Id);
        }

        await transaction.CommitAsync();
        return used;
    }
}
