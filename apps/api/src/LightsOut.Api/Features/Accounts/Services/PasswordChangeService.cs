using System.Net;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Sessions.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Features.Accounts.Services;

public sealed class PasswordChangeService(
    ICurrentPassword currentPassword,
    IAccountRepository accounts,
    Argon2idHasher hasher,
    IAccountSessions sessions,
    IEmailLinkService links,
    IAccountEmails emails,
    ISecurityRecorder recorder) : IPasswordChangeService
{
    public async Task<((string Key, bool StayLoggedIn)? Session, ProblemHttpResult? Refusal)> ChangeAsync(
        Guid accountId, ChangePasswordRequest request, string? key, IPAddress visitor)
    {
        // It takes long, so it must not run while the account is locked, as the work below does. So it comes
        // first, and a refused try costs a hash too. The session and the limit of the connection bound that.
        var passwordHash = await hasher.HashAsync(request.NewPassword!);
        (string, bool)? session = null;
        var refusal = await currentPassword.ConfirmAsync(accountId, request.CurrentPassword!, visitor, async _ =>
        {
            session = await sessions.ReplaceAllAsync(accountId, key);
            if (session is null)
            {
                // It ended since the request began, such as with a logout, which must not be undone.
                return ApiErrors.Problem(StatusCodes.Status401Unauthorized, "not_logged_in");
            }

            await accounts.SetPasswordHashAsync(accountId, passwordHash);
            await links.UseAllAsync(accountId, EmailLinkPurpose.ResetPassword);
            recorder.Add(SecurityRecordType.PasswordChanged, visitor, accountId);
            return null;
        });
        if (refusal is not null)
        {
            return (null, refusal);
        }

        // Only now, so that a change that was not saved sends nothing.
        emails.AddPasswordChanged(accountId, visitor);
        return (session, null);
    }
}
