using LightsOut.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Accounts;

public static class AccountLock
{
    /// <summary>
    /// Reads an account as it is now. Until the transaction ends, everyone else who locks or changes it
    /// waits, such as a sign-up. The lock lets others save rows that name the account, so a security
    /// record with a connection of its own does not wait.
    /// </summary>
    public static Task<Account?> LockAccountAsync(
        this AppDbContext database, string normalizedEmail, CancellationToken cancel = default) =>
        database.Users
            .FromSql($"""SELECT * FROM "Accounts" WHERE "NormalizedEmail" = {normalizedEmail} FOR NO KEY UPDATE""")
            // Otherwise, an account that was read before would keep its old values.
            .AsNoTracking()
            .SingleOrDefaultAsync(cancel);
}
