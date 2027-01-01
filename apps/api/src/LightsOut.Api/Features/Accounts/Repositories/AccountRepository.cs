using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Services;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Repositories;

/// <summary>
/// Its reads are not tracked: the context lives as long as the request, and would give a locked account
/// the values of an earlier read, such as an old password hash. Only a sign-up, which reads once, is tracked.
/// </summary>
public sealed class AccountRepository(AppDbContext database) : IAccountRepository
{
    public Task<AccountDetails?> FindDetailsAsync(Guid id) =>
        database.Users.Where(one => one.Id == id)
            .Select(one => new AccountDetails(one.UserName!, one.Email!))
            .SingleOrDefaultAsync();

    public Task<string?> FindAddressAsync(Guid id) =>
        database.Users.Where(one => one.Id == id).Select(one => one.NormalizedEmail).SingleOrDefaultAsync();

    public async Task<AccountState?> FindAsync(Guid id, CancellationToken cancel = default) =>
        ToState(await database.Users.AsNoTracking().SingleOrDefaultAsync(one => one.Id == id, cancel));

    public async Task<AccountState?> FindAsync(string email, CancellationToken cancel = default) =>
        ToState(await database.Users.AsNoTracking().SingleOrDefaultAsync(one => one.NormalizedEmail == email, cancel));

    public async Task<AccountState?> LockAsync(string email, CancellationToken cancel = default) =>
        ToState(await database.LockAccountAsync(email, cancel));

    public async Task<AccountState?> LockForChangeAsync(Guid id) => ToState(await database.LockAccountByIdAsync(id));

    public async Task<AccountState?> LockForSignUpAsync(string email)
    {
        await database.LockTextAsync(TextLock.Address, email);
        // The row too, because confirming the address changes it without the lock above.
        return ToState(await database.Users
            .FromSql($"""SELECT * FROM "Accounts" WHERE "NormalizedEmail" = {email} FOR UPDATE""")
            .SingleOrDefaultAsync());
    }

    public Task KeepAsync(Guid id) =>
        database.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Accounts" WHERE "Id" = {id} FOR KEY SHARE""");

    public async Task SaveSignUpAsync(SignedUpAccount account)
    {
        var next = new Account
        {
            Id = account.Id,
            UserName = account.DisplayName,
            NormalizedUserName = account.NormalizedName,
            Email = account.Email,
            NormalizedEmail = account.NormalizedEmail,
            PasswordHash = account.PasswordHash,
            Language = account.Language,
            SignedUpAt = account.SignedUpAt,
            TermsAcceptedAt = account.SignedUpAt,
            TermsVersion = account.TermsVersion,
            PrivacyVersion = account.PrivacyVersion,
        };
        // The locked one, which the context knows. So this is no query.
        if (database.Users.Local.FindEntry(account.Id) is { } old)
        {
            old.CurrentValues.SetValues(next);
        }
        else
        {
            database.Users.Add(next);
        }

        await database.SaveChangesAsync();
    }

    public Task ConfirmEmailAsync(Guid id) =>
        database.Users.Where(one => one.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.EmailConfirmed, true));

    public Task SetPasswordHashAsync(Guid id, string passwordHash) =>
        database.Users.Where(one => one.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.PasswordHash, passwordHash));

    public Task SetDisplayNameAsync(Guid id, string displayName, string name) =>
        database.Users.Where(one => one.Id == id)
            .ExecuteUpdateAsync(set => set
                .SetProperty(one => one.UserName, displayName)
                .SetProperty(one => one.NormalizedUserName, name));

    public async Task DeleteAsync(Guid id, DateTimeOffset now)
    {
        // The database deletes and empties the rest with it.
        await database.Users.Where(one => one.Id == id).ExecuteDeleteAsync();
        database.DeletedAccounts.Add(new DeletedAccount { AccountId = id, DeletedAt = now });
    }

    private static AccountState? ToState(Account? account) =>
        account is null ? null : new(
            account.Id,
            account.UserName!,
            account.Email!,
            account.NormalizedEmail!,
            account.EmailConfirmed,
            account.PasswordHash!,
            account.Language);
}
