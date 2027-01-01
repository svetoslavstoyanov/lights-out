using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Entities;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Sessions.Repositories;

public sealed class LoginAttemptRepository(AppDbContext database) : ILoginAttemptRepository
{
    public async Task<AttemptState> LockAsync(byte[] emailHash)
    {
        // Creates the row or locks the one that is there, in one step. The update changes nothing.
        // The row is tracked for the change below. A context that knew it already would keep its old
        // values, so the login lock uses a new one for every attempt.
        var row = (await database.LoginAttempts
            .FromSql($"""
                INSERT INTO "LoginAttempts" ("EmailHash", "Attempts") VALUES ({emailHash}, ARRAY[]::timestamptz[])
                ON CONFLICT ("EmailHash") DO UPDATE SET "EmailHash" = excluded."EmailHash"
                RETURNING *
                """)
            .ToListAsync()).Single();
        return new(row.Attempts, row.LockedUntil);
    }

    public async Task SetAttemptsAsync(byte[] emailHash, IEnumerable<DateTimeOffset> attempts)
    {
        // Without a query, because the context knows the locked row.
        var row = (await database.LoginAttempts.FindAsync(emailHash))!;
        row.Attempts = [.. attempts];
        row.LockedUntil = null;
    }

    public async Task<bool> TryLockAddressAsync(byte[] emailHash, int attempts, DateTimeOffset until) =>
        await database.LoginAttempts
            .Where(one => one.EmailHash == emailHash && one.Attempts.Count >= attempts)
            .ExecuteUpdateAsync(set => set
                .SetProperty(one => one.LockedUntil, until)
                .SetProperty(one => one.Attempts, new List<DateTimeOffset>())) > 0;

    public Task DeleteAsync(byte[] emailHash) =>
        database.LoginAttempts.Where(one => one.EmailHash == emailHash).ExecuteDeleteAsync();
}
