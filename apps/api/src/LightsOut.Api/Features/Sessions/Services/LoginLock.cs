using System.Net;
using System.Security.Cryptography;
using System.Text;
using LightsOut.Api.Accounts;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Sessions.Services;

/// <summary>
/// Locks an email address after 5 wrong passwords, with or without an account. Whoever checks a
/// password calls <see cref="TryStartAsync"/> before it, and one of the others after it. Every address
/// here is a normalised one. Whoever needs the row of an account too locks that one first, so that
/// nobody waits in a circle.
/// </summary>
public sealed class LoginLock(IDbContextFactory<AppDbContext> databases, TimeProvider time)
{
    private const int Allowed = 5;

    /// <summary>How long an attempt counts, and how long the lock takes.</summary>
    internal static readonly TimeSpan Period = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Counts an attempt before its password is checked, so that many at the same moment cannot pass
    /// together. The result is null if the password may be checked. Otherwise it is the time to wait,
    /// and nothing has changed.
    /// </summary>
    public async Task<TimeSpan?> TryStartAsync(string email)
    {
        // A context of its own, because one that knows the row already would keep its old values.
        await using var database = await databases.CreateDbContextAsync();
        await using var transaction = await database.Database.BeginTransactionAsync();
        // Creates the row or locks the one that is there, in one step. The update changes nothing.
        var row = (await database.LoginAttempts
            .FromSql($"""
                INSERT INTO "LoginAttempts" ("EmailHash", "Attempts") VALUES ({HashOf(email)}, ARRAY[]::timestamptz[])
                ON CONFLICT ("EmailHash") DO UPDATE SET "EmailHash" = excluded."EmailHash"
                RETURNING *
                """)
            .ToListAsync()).Single();
        var now = time.GetUtcNow();
        if (row.LockedUntil > now)
        {
            return row.LockedUntil - now;
        }

        List<DateTimeOffset> recent = [.. row.Attempts.Where(at => at + Period > now)];
        if (recent.Count >= Allowed)
        {
            // All are still being checked, or the API stopped before it knew the results.
            return recent.Min() + Period - now;
        }

        row.Attempts = [.. recent, now];
        row.LockedUntil = null;
        await database.SaveChangesAsync();
        await transaction.CommitAsync();
        return null;
    }

    /// <summary>Records a wrong password. After the last attempt that was left, the lock starts.</summary>
    public async Task FailAsync(string email, IPAddress visitor)
    {
        await using var database = await databases.CreateDbContextAsync();
        await using var transaction = await database.Database.BeginTransactionAsync();
        // The account cannot be deleted before the records with it are saved.
        var account = await database.LockAccountAsync(email);
        new SecurityRecorder(database, time).Add(SecurityRecordType.LoginFailed, visitor, account?.Id);
        var hash = HashOf(email);
        var lockedUntil = time.GetUtcNow() + Period;
        // It empties the list, so of several failures at the same moment only one starts the lock.
        if (await database.LoginAttempts
            .Where(one => one.EmailHash == hash && one.Attempts.Count >= Allowed)
            .ExecuteUpdateAsync(set => set
                .SetProperty(one => one.LockedUntil, lockedUntil)
                .SetProperty(one => one.Attempts, new List<DateTimeOffset>())) > 0)
        {
            new SecurityRecorder(database, time).Add(SecurityRecordType.LoginLocked, visitor, account?.Id);
        }

        await database.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    /// <summary>After the right password, in the transaction of the caller.</summary>
    public static Task ForgetAsync(AppDbContext database, string email)
    {
        var hash = HashOf(email);
        return database.LoginAttempts.Where(one => one.EmailHash == hash).ExecuteDeleteAsync();
    }

    private static byte[] HashOf(string email) => SHA256.HashData(Encoding.UTF8.GetBytes(email));
}
