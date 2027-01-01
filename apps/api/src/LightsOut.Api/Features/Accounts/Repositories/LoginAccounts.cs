using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Contracts;
using LightsOut.Api.Features.Accounts.Entities;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Repositories;

public sealed class LoginAccounts(AppDbContext database) : ILoginAccounts
{
    // Not tracked: the context lives as long as the request, and would give the locked account the values
    // of this earlier read, such as an old password hash.
    public async Task<LoginAccount?> FindAsync(string email) =>
        ToLoginAccount(await database.Users.AsNoTracking().SingleOrDefaultAsync(one => one.NormalizedEmail == email));

    public async Task<LoginAccount?> LockAsync(string email) => ToLoginAccount(await database.LockAccountAsync(email));

    public Task KeepAsync(Guid accountId) =>
        database.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Accounts" WHERE "Id" = {accountId} FOR KEY SHARE""");

    public Task SetPasswordHashAsync(Guid accountId, string passwordHash) =>
        database.Users.Where(one => one.Id == accountId)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.PasswordHash, passwordHash));

    private static LoginAccount? ToLoginAccount(Account? account) =>
        account is null ? null : new(account.Id, account.PasswordHash!, account.EmailConfirmed);
}
