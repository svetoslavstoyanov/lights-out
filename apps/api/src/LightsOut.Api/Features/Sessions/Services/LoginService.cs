using System.Net;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Contracts;
using LightsOut.Api.Features.Sessions.Contracts;
using LightsOut.Api.Features.Sessions.Requests;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace LightsOut.Api.Features.Sessions.Services;

public sealed class LoginService(
    ITransactions transactions,
    ILoginAccounts accounts,
    ILoginLock logins,
    Argon2idHasher hasher,
    ILookupNormalizer normalizer,
    ISessionService sessions,
    ISecurityRecorder recorder) : ILoginService
{
    public async Task<(string? Key, ProblemHttpResult? Refusal)> LogInAsync(
        LogInRequest request, string? oldKey, IPAddress visitor)
    {
        var email = normalizer.NormalizeEmail(request.Email!);
        if (await logins.TryStartAsync(email) is { } wait)
        {
            return (null, ApiErrors.TooManyRequests("login_locked", wait));
        }

        while (await CheckAsync(email, request.Password!) is var (account, hash))
        {
            if (await TryStartSessionAsync(email, account, hash, request.StayLoggedIn!.Value, oldKey, visitor) is { } key)
            {
                return (key, null);
            }

            // The account changed during the check, so the password is checked again with what it is now.
        }

        await logins.FailAsync(email, visitor);
        return (null, ApiErrors.Problem(StatusCodes.Status401Unauthorized, "invalid_credentials"));
    }

    public async Task LogOutAsync(Guid accountId, string? key, IPAddress visitor)
    {
        await using var transaction = await transactions.BeginAsync();
        // The record needs the account, and a deletion locks the account before its sessions. In another
        // order, the two would wait for each other. If the account is gone, so is the session.
        await accounts.KeepAsync(accountId);
        // Null if another request has ended the session since this one found it, such as after two
        // clicks. That one has the record, and this player is logged out too.
        if (await sessions.EndAsync(key) is { } endedFor)
        {
            recorder.Add(SecurityRecordType.LoggedOut, visitor, endedFor);
        }

        await transaction.CommitAsync();
    }

    /// <summary>
    /// The account that may log in with this password, or null. The hash is the one to store, which is
    /// new if the settings of the stored one are not today's. It takes long, so nothing in the database
    /// is locked meanwhile.
    /// </summary>
    private async Task<(LoginAccount Account, string Hash)?> CheckAsync(string email, string password)
    {
        var account = await accounts.FindAsync(email);
        if (account is null)
        {
            // Only for the same work. It costs as much as a check.
            await hasher.HashAsync(password);
            return null;
        }

        // The password first, so that an unconfirmed address takes as long as any other.
        var result = await hasher.VerifyAsync(account.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed || !account.EmailConfirmed)
        {
            return null;
        }

        return (account, result == PasswordVerificationResult.SuccessRehashNeeded
            ? await hasher.HashAsync(password)
            : account.PasswordHash);
    }

    /// <summary>Returns the key, or null if the password changed or the account was deleted since the check.</summary>
    private async Task<string?> TryStartSessionAsync(
        string email, LoginAccount account, string hash, bool stayLoggedIn, string? oldKey, IPAddress visitor)
    {
        await using var transaction = await transactions.BeginAsync();
        var current = await accounts.LockAsync(email);
        // Every hash has its own salt, so it changes even with the same password, such as when another
        // login has just stored a new hash. This needs the values of now, not those of the check.
        if (current?.PasswordHash != account.PasswordHash)
        {
            return null;
        }

        if (hash != account.PasswordHash)
        {
            await accounts.SetPasswordHashAsync(account.Id, hash);
        }

        await logins.ForgetAsync(email);
        await sessions.EndAsync(oldKey);
        var key = sessions.Add(account.Id, stayLoggedIn);
        recorder.Add(SecurityRecordType.LoggedIn, visitor, account.Id);
        await transaction.CommitAsync();
        return key;
    }
}
