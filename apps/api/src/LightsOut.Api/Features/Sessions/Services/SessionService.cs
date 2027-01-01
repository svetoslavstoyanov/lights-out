using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using LightsOut.Api.Features.Sessions.Contracts;
using LightsOut.Api.Features.Sessions.Repositories;

namespace LightsOut.Api.Features.Sessions.Services;

public sealed class SessionService(ISessionRepository sessions, TimeProvider time) : ISessionService, IAccountSessions
{
    /// <summary>32 bytes in base64url.</summary>
    private const int KeyLength = 43;

    public string Add(Guid accountId, bool stayLoggedIn)
    {
        var key = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        sessions.Add(HashOf(key), accountId, stayLoggedIn, time.GetUtcNow());
        return key;
    }

    public async Task<Guid?> FindAccountAsync(string? key)
    {
        if (key?.Length != KeyLength)
        {
            return null;
        }

        var hash = HashOf(key);
        var now = time.GetUtcNow();
        var session = await sessions.FindAsync(hash);
        if (session is null || session.LastActivityAt <= now - IdleTime(session.StayLoggedIn))
        {
            return null;
        }

        var minuteAgo = now - TimeSpan.FromMinutes(1);
        if (session.LastActivityAt < minuteAgo)
        {
            await sessions.SetLastActivityAsync(hash, now, before: minuteAgo);
        }

        return session.AccountId;
    }

    public async Task<Guid?> EndAsync(string? key) =>
        key?.Length == KeyLength ? await sessions.DeleteAsync(HashOf(key)) : null;

    public Task EndAllAsync(Guid accountId) => sessions.DeleteAllAsync(accountId);

    public async Task<(string Key, bool StayLoggedIn)?> ReplaceAllAsync(Guid accountId, string? key)
    {
        // Locked, because a login to another account in the same browser ends it without the lock of this
        // account.
        if (key?.Length != KeyLength || await sessions.LockAsync(HashOf(key), accountId) is not { } current)
        {
            return null;
        }

        await sessions.DeleteAllAsync(accountId);
        return (Add(accountId, current.StayLoggedIn), current.StayLoggedIn);
    }

    /// <summary>A session ends when its last activity is this long ago.</summary>
    internal static TimeSpan IdleTime(bool stayLoggedIn) => stayLoggedIn ? TimeSpan.FromDays(14) : TimeSpan.FromHours(24);

    // Of the text and not of the bytes in it, because several texts stand for the same bytes.
    private static byte[] HashOf(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));
}
