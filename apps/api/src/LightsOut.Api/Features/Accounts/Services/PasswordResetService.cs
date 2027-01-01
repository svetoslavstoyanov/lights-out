using System.Net;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Sessions.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Features.Accounts.Services;

public sealed class PasswordResetService(
    ITransactions transactions,
    IAccountRepository accounts,
    IEmailLinkService links,
    ILoginLock logins,
    IAccountSessions sessions,
    Argon2idHasher hasher,
    IAccountEmails emails,
    ISecurityRecorder recorder) : IPasswordResetService
{
    public async Task<ProblemHttpResult?> ResetAsync(ResetPasswordRequest request, IPAddress visitor)
    {
        // Before the password is hashed, so that a request without a valid link costs little.
        var (link, state) = await links.FindAsync(request.Token!, EmailLinkPurpose.ResetPassword);
        if (state is not EmailLinkState.Valid)
        {
            return EmailLinkService.DoesNotWork(state);
        }

        var email = await accounts.FindAddressAsync(link!.AccountId);
        if (email is null)
        {
            // Deleted since the query before, together with the link.
            return EmailLinkService.DoesNotWork(EmailLinkState.Unknown);
        }

        // It takes long, so nothing in the database is locked meanwhile.
        var passwordHash = await hasher.HashAsync(request.Password!);
        if (!await TryUseAsync(link, email, passwordHash, visitor))
        {
            (_, state) = await links.FindAsync(request.Token!, EmailLinkPurpose.ResetPassword);
            return EmailLinkService.DoesNotWork(state);
        }

        // Only now, so that a reset that was not saved sends nothing.
        emails.AddPasswordChanged(link.AccountId, visitor);
        return null;
    }

    /// <summary>Changes nothing if the link stopped working while the password was hashed.</summary>
    private async Task<bool> TryUseAsync(EmailLinkDetails link, string email, string passwordHash, IPAddress visitor)
    {
        await using var transaction = await transactions.BeginAsync();
        // A login with the old password waits here too. It starts its session before this reset, which
        // then ends it, or sees the new hash.
        await accounts.LockAsync(email);
        if (!await links.TryUseAsync(link))
        {
            return false;
        }

        await accounts.SetPasswordHashAsync(link.AccountId, passwordHash);
        await sessions.EndAllAsync(link.AccountId);
        await logins.ForgetAsync(email);
        recorder.Add(SecurityRecordType.PasswordReset, visitor, link.AccountId);
        await transaction.CommitAsync();
        return true;
    }
}
