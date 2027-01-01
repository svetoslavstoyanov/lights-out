using System.Net;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Sessions.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>Sets a new password with a link.</summary>
public sealed class PasswordResets(
    AppDbContext database,
    EmailLinks links,
    ILoginLock logins,
    IAccountSessions sessions,
    Argon2idHasher hasher,
    AccountEmails emails,
    ISecurityRecorder recorder)
{
    /// <summary>Returns null if the new password is set, and otherwise the reason.</summary>
    public async Task<ProblemHttpResult?> ResetAsync(ResetPasswordRequest request, IPAddress visitor)
    {
        // Before the password is hashed, so that a request without a valid link costs little.
        var link = await FindLinkAsync(request);
        if (links.StateOf(link) is not EmailLinkState.Valid and var state)
        {
            return EmailLinks.DoesNotWork(state);
        }

        var email = await database.Users.Where(one => one.Id == link!.AccountId)
            .Select(one => one.NormalizedEmail).SingleOrDefaultAsync();
        if (email is null)
        {
            // Deleted since the query before, together with the link.
            return EmailLinks.DoesNotWork(EmailLinkState.Unknown);
        }

        // It takes long, so nothing in the database is locked meanwhile.
        var passwordHash = await hasher.HashAsync(request.Password!);
        if (!await TryUseAsync(link!, email, passwordHash, visitor))
        {
            return EmailLinks.DoesNotWork(links.StateOf(await FindLinkAsync(request)));
        }

        // Only now, so that a reset that was not saved sends nothing.
        emails.AddPasswordChanged(link!.AccountId, visitor);
        return null;
    }

    private Task<EmailLink?> FindLinkAsync(ResetPasswordRequest request) =>
        EmailLinks.FindAsync(database, request.Token!, EmailLinkPurpose.ResetPassword);

    /// <summary>Changes nothing if the link stopped working while the password was hashed.</summary>
    private async Task<bool> TryUseAsync(EmailLink link, string email, string passwordHash, IPAddress visitor)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        // A login with the old password waits here too. It starts its session before this reset, which
        // then ends it, or sees the new hash.
        await database.LockAccountAsync(email);
        if (!await links.TryUseAsync(database, link))
        {
            return false;
        }

        await database.Users.Where(one => one.Id == link.AccountId)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.PasswordHash, passwordHash));
        await sessions.EndAllAsync(link.AccountId);
        await logins.ForgetAsync(email);
        recorder.Add(SecurityRecordType.PasswordReset, visitor, link.AccountId);
        await database.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }
}
