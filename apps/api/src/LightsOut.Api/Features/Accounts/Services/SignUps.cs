using System.Net;
using LightsOut.Api.Common.Email;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Requests;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>
/// Creates accounts. A caller must not learn whether an address has one: the answer, the name that is
/// held and, as far as possible, the work are the same for a new, an unconfirmed and a confirmed address.
/// </summary>
public sealed class SignUps(
    AppDbContext database,
    Argon2idHasher hasher,
    ILookupNormalizer normalizer,
    DisplayNames names,
    EmailLimits limits,
    EmailTexts texts,
    AccountEmails emails,
    ISecurityRecorder recorder,
    TimeProvider time)
{
    /// <summary>Returns false if the display name is taken. Every other result looks the same.</summary>
    public async Task<bool> TryAddAsync(SignUpRequest request, IPAddress visitor)
    {
        // Always, because it takes most of the time, and before the locks, so that nobody waits for it.
        var passwordHash = await hasher.HashAsync(request.Password!);
        var email = normalizer.NormalizeEmail(request.Email!);

        await using var transaction = await database.Database.BeginTransactionAsync();
        // Always the name first. Who holds an address then waits for nobody, so there is no deadlock.
        var name = await names.LockAsync(request.DisplayName!);
        await database.LockTextAsync(TextLock.Address, email);
        // The row too, because confirming the address changes it without the locks above.
        var account = await database.Users
            .FromSql($"""SELECT * FROM "Accounts" WHERE "NormalizedEmail" = {email} FOR UPDATE""")
            .SingleOrDefaultAsync();
        // A confirmed account keeps its name, also against a sign-up with its own address.
        var replacedId = account is { EmailConfirmed: false } ? account.Id : (Guid?)null;
        if (await names.IsTakenAsync(name, replacedId, account?.Id))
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

    /// <summary>Holds the name as an unconfirmed account would. The account itself does not change.</summary>
    private async Task ReserveNameAsync(Guid accountId, string name)
    {
        // Not an update, because the cleanup may delete the old row at the same moment.
        await database.ReservedNames.Where(one => one.AccountId == accountId).ExecuteDeleteAsync();
        database.ReservedNames.Add(
            new ReservedName { AccountId = accountId, NormalizedName = name, ReservedAt = time.GetUtcNow() });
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

        recorder.Add(SecurityRecordType.SignedUp, visitor, account.Id);
        await database.SaveChangesAsync();
        // Also for a new account, which has none: a confirmed one needs two queries as well.
        await database.EmailLinks
            .Where(link => link.AccountId == account.Id && link.ReplacedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(link => link.ReplacedAt, now));
    }
}
