using System.Net;
using LightsOut.Api.Accounts;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Requests;
using LightsOut.Api.Features.Sessions.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Sessions.Services;

/// <summary>
/// Starts sessions with an email address and a password. A caller must not learn whether an address has
/// an account: every failed login has the same answer and, as far as possible, the same work.
/// </summary>
public sealed class LogIns(
    AppDbContext database,
    LoginLock logins,
    Argon2idHasher hasher,
    ILookupNormalizer normalizer,
    SessionStore sessions,
    SecurityRecorder recorder)
{
    /// <summary>
    /// Returns the key of a new session, or the reason why there is none. <paramref name="oldKey"/> is
    /// the one that the browser had. Its session ends only if the login succeeds.
    /// </summary>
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
            if (await TryStartSessionAsync(account, hash, request.StayLoggedIn!.Value, oldKey, visitor) is { } key)
            {
                return (key, null);
            }

            // The account changed during the check, so the password is checked again with what it is now.
        }

        await logins.FailAsync(email, visitor);
        return (null, ApiErrors.Problem(StatusCodes.Status401Unauthorized, "invalid_credentials"));
    }

    /// <summary>
    /// The account that may log in with this password, or null. The hash is the one to store, which is
    /// new if the settings of the stored one are not today's. It takes long, so nothing in the database
    /// is locked meanwhile.
    /// </summary>
    private async Task<(Account Account, string Hash)?> CheckAsync(string email, string password)
    {
        var account = await database.Users.AsNoTracking().SingleOrDefaultAsync(one => one.NormalizedEmail == email);
        if (account is null)
        {
            // Only for the same work. It costs as much as a check.
            await hasher.HashAsync(password);
            return null;
        }

        // The password first, so that an unconfirmed address takes as long as any other.
        var result = await hasher.VerifyAsync(account.PasswordHash!, password);
        if (result == PasswordVerificationResult.Failed || !account.EmailConfirmed)
        {
            return null;
        }

        return (account, result == PasswordVerificationResult.SuccessRehashNeeded
            ? await hasher.HashAsync(password)
            : account.PasswordHash!);
    }

    /// <summary>Returns the key, or null if the password changed or the account was deleted since the check.</summary>
    private async Task<string?> TryStartSessionAsync(
        Account account, string hash, bool stayLoggedIn, string? oldKey, IPAddress visitor)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        var current = await database.LockAccountAsync(account.NormalizedEmail!);
        // Every hash has its own salt, so it changes even with the same password, such as when another
        // login has just stored a new hash.
        if (current?.PasswordHash != account.PasswordHash)
        {
            return null;
        }

        if (hash != account.PasswordHash)
        {
            await database.Users.Where(one => one.Id == account.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(one => one.PasswordHash, hash));
        }

        await LoginLock.ForgetAsync(database, account.NormalizedEmail!);
        await SessionStore.EndAsync(database, oldKey);
        var key = sessions.Add(database, account.Id, stayLoggedIn);
        recorder.Add(database, SecurityRecordType.LoggedIn, visitor, account.Id);
        await database.SaveChangesAsync();
        await transaction.CommitAsync();
        return key;
    }
}
