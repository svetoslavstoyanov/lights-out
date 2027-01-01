using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Entities;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Sessions.Services;

/// <summary>Starts, finds and ends sessions.</summary>
public sealed class SessionStore(TimeProvider time)
{
    /// <summary>32 bytes in base64url.</summary>
    private const int KeyLength = 43;

    /// <summary>Adds a session that the caller saves. The result is its key, which nothing else keeps.</summary>
    public string Add(AppDbContext database, Guid accountId, bool stayLoggedIn)
    {
        var key = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var now = time.GetUtcNow();
        database.Sessions.Add(new Session
        {
            KeyHash = HashOf(key),
            AccountId = accountId,
            StayLoggedIn = stayLoggedIn,
            StartedAt = now,
            LastActivityAt = now,
        });
        return key;
    }

    /// <summary>
    /// The account of the session with this key, or null if there is none that is still valid. Counts
    /// as activity.
    /// </summary>
    public async Task<Guid?> FindAccountAsync(AppDbContext database, string? key)
    {
        if (key?.Length != KeyLength)
        {
            return null;
        }

        var hash = HashOf(key);
        var now = time.GetUtcNow();
        var session = await database.Sessions.AsNoTracking().SingleOrDefaultAsync(one => one.KeyHash == hash);
        if (session is null || session.LastActivityAt <= now - IdleTime(session.StayLoggedIn))
        {
            return null;
        }

        var minuteAgo = now - TimeSpan.FromMinutes(1);
        if (session.LastActivityAt < minuteAgo)
        {
            // Changes nothing if another request has written it, or if the session was deleted meanwhile.
            await database.Sessions.Where(one => one.KeyHash == hash && one.LastActivityAt < minuteAgo)
                .ExecuteUpdateAsync(set => set.SetProperty(one => one.LastActivityAt, now));
        }

        return session.AccountId;
    }

    /// <summary>
    /// Deletes the session with this key, if there is one, and returns its account. Of several calls at
    /// the same moment, only one gets it. Whoever needs the row of an account too locks that one first,
    /// so that nobody waits in a circle.
    /// </summary>
    public static async Task<Guid?> EndAsync(AppDbContext database, string? key)
    {
        if (key?.Length != KeyLength)
        {
            return null;
        }

        var ended = await database.Database
            .SqlQuery<Guid?>($"""DELETE FROM "Sessions" WHERE "KeyHash" = {HashOf(key)} RETURNING "AccountId" AS "Value" """)
            .ToListAsync();
        return ended.SingleOrDefault();
    }

    /// <summary>
    /// Replaces all sessions of an account by a new one that goes on for the browser with this key, with
    /// the same choice to stay logged in. Returns null and changes nothing if its session has ended. The
    /// caller has locked the account, and saves the new session in the same transaction.
    /// </summary>
    public async Task<(string Key, bool StayLoggedIn)?> ReplaceAllAsync(AppDbContext database, Guid accountId, string? key)
    {
        if (key?.Length != KeyLength)
        {
            return null;
        }

        // Locked, because a login to another account in the same browser ends it without the lock of this
        // account.
        var current = await database.Sessions
            .FromSql($"""SELECT * FROM "Sessions" WHERE "KeyHash" = {HashOf(key)} AND "AccountId" = {accountId} FOR UPDATE""")
            .AsNoTracking()
            .SingleOrDefaultAsync();
        if (current is null)
        {
            return null;
        }

        await database.Sessions.Where(one => one.AccountId == accountId).ExecuteDeleteAsync();
        return (Add(database, accountId, current.StayLoggedIn), current.StayLoggedIn);
    }

    /// <summary>
    /// Deletes the sessions that ended before this time. It leaves those that someone changes or deletes
    /// right now for the next run. A password reset or change deletes several too, and in another order
    /// the two would wait for each other.
    /// </summary>
    public static Task DeleteEndedAsync(AppDbContext database, DateTimeOffset now, CancellationToken cancel) =>
        database.Database.ExecuteSqlAsync($"""
            DELETE FROM "Sessions" WHERE "KeyHash" IN
                (SELECT "KeyHash" FROM "Sessions"
                WHERE "LastActivityAt" <=
                    CASE WHEN "StayLoggedIn" THEN {now - IdleTime(stayLoggedIn: true)} ELSE {now - IdleTime(stayLoggedIn: false)} END
                FOR UPDATE SKIP LOCKED)
            """, cancel);

    /// <summary>A session ends when its last activity is this long ago.</summary>
    private static TimeSpan IdleTime(bool stayLoggedIn) => stayLoggedIn ? TimeSpan.FromDays(14) : TimeSpan.FromHours(24);

    // Of the text and not of the bytes in it, because several texts stand for the same bytes.
    private static byte[] HashOf(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));
}
