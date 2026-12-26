using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using LightsOut.Api.Data;
using LightsOut.Api.Email;
using LightsOut.Api.Passwords;
using LightsOut.Api.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Accounts;

/// <summary>
/// Creates accounts. A caller must not learn whether an address has one: the answer, the name that is
/// held and, as far as possible, the work are the same for a new, an unconfirmed and a confirmed address.
/// </summary>
public sealed class SignUps(
    AppDbContext database,
    Argon2idHasher hasher,
    ILookupNormalizer normalizer,
    EmailLimits limits,
    EmailTexts texts,
    AccountEmails emails,
    SecurityRecorder recorder,
    TimeProvider time)
{
    // The first key of a lock, so that a name never waits for an address.
    private const int NameLock = 1;
    private const int AddressLock = 2;

    /// <summary>Returns false if the display name is taken. Every other result looks the same.</summary>
    public async Task<bool> TryAddAsync(SignUpRequest request, IPAddress visitor)
    {
        // Always, because it takes most of the time, and before the locks, so that nobody waits for it.
        var passwordHash = await hasher.HashAsync(request.Password!);
        var name = normalizer.NormalizeName(request.DisplayName!);
        var email = normalizer.NormalizeEmail(request.Email!);

        await using var transaction = await database.Database.BeginTransactionAsync();
        // Always the name first. Who holds an address then waits for nobody, so there is no deadlock.
        await LockAsync(NameLock, name);
        await LockAsync(AddressLock, email);
        // The row too, because confirming the address changes it without the locks above.
        var account = await database.Users
            .FromSql($"""SELECT * FROM "Accounts" WHERE "NormalizedEmail" = {email} FOR UPDATE""")
            .SingleOrDefaultAsync();
        if (await IsTakenAsync(name, account))
        {
            return false;
        }

        // Nobody can take the name any more, so the place is lost only if the database fails.
        if (!limits.SignUps.TryEnter(email, out _))
        {
            // First, because the record has a connection of its own and would wait for the row of the account.
            await transaction.RollbackAsync();
            await limits.SignUps.RecordRefusalAsync(email, visitor, account?.Id);
            return true;
        }

        if (account is { EmailConfirmed: true })
        {
            await ReserveNameAsync(account.Id, name);
        }
        else
        {
            await SaveAccountAsync(account, request, name, email, passwordHash, visitor);
        }

        await transaction.CommitAsync();
        emails.AddSignedUp(email, account is { EmailConfirmed: true }, visitor);
        return true;
    }

    /// <summary>
    /// Waits for every other sign-up with this name or address, until the transaction ends. Each
    /// query after it sees what the others saved.
    /// </summary>
    private async Task LockAsync(int kind, string text)
    {
        // Two texts with the same number only wait for each other without need.
        var number = BinaryPrimitives.ReadInt32LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        await database.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({kind}, {number})");
    }

    /// <summary>
    /// Whether another address holds the name, or a confirmed account has it. Both tables are read in
    /// one query, so that the time does not show which one has the name.
    /// </summary>
    private Task<bool> IsTakenAsync(string name, Account? account)
    {
        var id = account?.Id;
        var unconfirmedId = account is { EmailConfirmed: false } ? id : null;
        return database.Users
            .Where(one => one.NormalizedUserName == name && one.Id != unconfirmedId)
            .Select(one => one.Id)
            .Concat(database.ReservedNames
                .Where(one => one.NormalizedName == name && one.AccountId != id)
                .Select(one => one.AccountId))
            .AnyAsync();
    }

    /// <summary>Holds the name as an unconfirmed account would. The account itself does not change.</summary>
    private async Task ReserveNameAsync(Guid accountId, string name)
    {
        var now = time.GetUtcNow();
        if (await database.ReservedNames.FindAsync(accountId) is { } reserved)
        {
            reserved.NormalizedName = name;
            reserved.ReservedAt = now;
        }
        else
        {
            database.ReservedNames.Add(new ReservedName { AccountId = accountId, NormalizedName = name, ReservedAt = now });
        }

        await database.SaveChangesAsync();
    }

    /// <summary>Creates the account, or replaces everything in an unconfirmed one.</summary>
    private async Task SaveAccountAsync(
        Account? old, SignUpRequest request, string name, string email, string passwordHash, IPAddress visitor)
    {
        var now = time.GetUtcNow();
        var account = new Account
        {
            Id = old?.Id ?? Guid.NewGuid(),
            UserName = request.DisplayName,
            NormalizedUserName = name,
            Email = request.Email,
            NormalizedEmail = email,
            PasswordHash = passwordHash,
            Language = texts.KnownLanguage(request.Language!),
            SignedUpAt = now,
            TermsAcceptedAt = now,
            TermsVersion = request.TermsVersion!,
            PrivacyVersion = request.PrivacyVersion!,
        };
        if (old is null)
        {
            database.Users.Add(account);
        }
        else
        {
            database.Entry(old).CurrentValues.SetValues(account);
        }

        recorder.Add(database, SecurityRecordType.SignedUp, visitor, account.Id);
        await database.SaveChangesAsync();
        // Also for a new account, which has none: a confirmed one needs two queries as well.
        await database.EmailLinks
            .Where(link => link.AccountId == account.Id && link.ReplacedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(link => link.ReplacedAt, now));
    }
}
