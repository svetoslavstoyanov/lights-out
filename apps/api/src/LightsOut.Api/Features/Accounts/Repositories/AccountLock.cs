using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Repositories;

/// <summary>The first key of a lock on a text, so that a name never waits for an address.</summary>
public enum TextLock
{
    Name = 1,
    Address = 2,
}

public static class AccountLock
{
    /// <summary>Waits for every other transaction with a lock on this text, until the transaction ends.</summary>
    public static Task LockTextAsync(this AppDbContext database, TextLock kind, string text)
    {
        // Two texts with the same number only wait for each other without need.
        var number = BinaryPrimitives.ReadInt32LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        return database.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({(int)kind}, {number})");
    }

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

    /// <summary>
    /// Reads an account as it is now, or null if it is gone, for a change of its name or password or for
    /// its deletion. Until the transaction ends, everyone else who locks or changes it waits, and so does
    /// everyone who saves a row that names it, such as a security record with a connection of its own.
    /// </summary>
    public static Task<Account?> LockAccountByIdAsync(
        this AppDbContext database, Guid accountId, CancellationToken cancel = default) =>
        database.Users
            .FromSql($"""SELECT * FROM "Accounts" WHERE "Id" = {accountId} FOR UPDATE""")
            .AsNoTracking()
            .SingleOrDefaultAsync(cancel);
}
