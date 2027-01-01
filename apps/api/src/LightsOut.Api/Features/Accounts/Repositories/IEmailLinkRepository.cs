using LightsOut.Api.Features.Accounts.Entities;

namespace LightsOut.Api.Features.Accounts.Repositories;

/// <summary>A link as it was read.</summary>
public sealed record EmailLinkDetails(
    Guid Id,
    Guid AccountId,
    EmailLinkPurpose Purpose,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? UsedAt,
    DateTimeOffset? ReplacedAt);

/// <summary>
/// An open link is neither used nor replaced. It can be too old. Whoever changes more than one link of an
/// account locks the account first, so that nobody waits in a circle.
/// </summary>
public interface IEmailLinkRepository
{
    Task<Guid[]> FindOpenAsync(Guid accountId, EmailLinkPurpose purpose, CancellationToken cancel);

    Task<EmailLinkDetails?> FindAsync(byte[] tokenHash, EmailLinkPurpose purpose);

    /// <summary>It saves at once.</summary>
    Task AddAsync(EmailLinkDetails link, byte[] tokenHash, DateTimeOffset now, CancellationToken cancel);

    /// <summary>
    /// Uses up an open link that is not too old. Of several uses at the same moment, only one gets true.
    /// </summary>
    Task<bool> TryUseAsync(EmailLinkDetails link, DateTimeOffset now);

    Task UseOpenAsync(Guid accountId, EmailLinkPurpose purpose, DateTimeOffset now);

    /// <summary>Replaces those of these links that are still open.</summary>
    Task ReplaceOpenAsync(Guid[] ids, DateTimeOffset now);

    /// <summary>Replaces every link of an account, also a used one.</summary>
    Task ReplaceAllAsync(Guid accountId, DateTimeOffset now);

    Task DeleteAsync(Guid id);
}
