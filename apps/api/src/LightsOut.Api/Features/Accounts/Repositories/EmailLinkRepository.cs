using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Repositories;

public sealed class EmailLinkRepository(AppDbContext database) : IEmailLinkRepository
{
    public Task<Guid[]> FindOpenAsync(Guid accountId, EmailLinkPurpose purpose, CancellationToken cancel) =>
        Open(accountId, purpose).Select(link => link.Id).ToArrayAsync(cancel);

    // Not tracked, because a link is read again after it could not be used.
    public async Task<EmailLinkDetails?> FindAsync(byte[] tokenHash, EmailLinkPurpose purpose) =>
        await database.EmailLinks.AsNoTracking()
            .SingleOrDefaultAsync(link => link.TokenHash == tokenHash && link.Purpose == purpose) is { } link
            ? new(link.Id, link.AccountId, link.Purpose, link.ExpiresAt, link.UsedAt, link.ReplacedAt)
            : null;

    public Task AddAsync(EmailLinkDetails link, byte[] tokenHash, DateTimeOffset now, CancellationToken cancel)
    {
        database.EmailLinks.Add(new EmailLink
        {
            Id = link.Id,
            AccountId = link.AccountId,
            Purpose = link.Purpose,
            TokenHash = tokenHash,
            CreatedAt = now,
            ExpiresAt = link.ExpiresAt,
        });
        return database.SaveChangesAsync(cancel);
    }

    // In one step with its check. A second use waits here, and then the link is no longer open.
    public async Task<bool> TryUseAsync(EmailLinkDetails link, DateTimeOffset now) =>
        await Open(link.AccountId, link.Purpose)
            .Where(one => one.Id == link.Id && one.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.UsedAt, now)) > 0;

    public Task UseOpenAsync(Guid accountId, EmailLinkPurpose purpose, DateTimeOffset now) =>
        Open(accountId, purpose).ExecuteUpdateAsync(set => set.SetProperty(one => one.UsedAt, now));

    public Task ReplaceOpenAsync(Guid[] ids, DateTimeOffset now) =>
        database.EmailLinks
            .Where(one => ids.Contains(one.Id) && one.UsedAt == null && one.ReplacedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.ReplacedAt, now));

    public Task ReplaceAllAsync(Guid accountId, DateTimeOffset now) =>
        database.EmailLinks
            .Where(link => link.AccountId == accountId && link.ReplacedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(link => link.ReplacedAt, now));

    public Task DeleteAsync(Guid id) => database.EmailLinks.Where(one => one.Id == id).ExecuteDeleteAsync();

    private IQueryable<EmailLink> Open(Guid accountId, EmailLinkPurpose purpose) =>
        database.EmailLinks.Where(link =>
            link.AccountId == accountId && link.Purpose == purpose && link.UsedAt == null && link.ReplacedAt == null);
}
