using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>A link that was just saved.</summary>
/// <param name="Token">For the email. Nothing else keeps it.</param>
/// <param name="Older">The links that this one replaces when its email is sent.</param>
public sealed record NewEmailLink(Guid Id, string Token, Guid[] Older);

/// <summary>
/// The links in emails. Whoever changes more than one link of an account locks the account first, so that
/// nobody waits in a circle.
/// </summary>
public interface IEmailLinkService
{
    /// <summary>
    /// Saves a new link beside the older ones. The caller has locked the account, so that a sign-up
    /// comes either before this link or after it, and then replaces it.
    /// </summary>
    Task<NewEmailLink> AddAsync(Guid accountId, EmailLinkPurpose purpose, CancellationToken cancel);

    /// <summary>
    /// Replaces the links that were there before this one, and no newer one. The caller has locked the
    /// account.
    /// </summary>
    Task ReplaceOlderAsync(NewEmailLink link);

    /// <summary>The link with this token and its state. Without one for this purpose, it is null and unknown.</summary>
    Task<(EmailLinkDetails? Link, EmailLinkState State)> FindAsync(string token, EmailLinkPurpose purpose);

    /// <summary>Only the state of the link with this token.</summary>
    Task<EmailLinkState> CheckAsync(string token, EmailLinkPurpose purpose);

    /// <summary>
    /// Uses up a link. Of several uses at the same moment, only one gets true. The caller has locked
    /// the account, and does what the link is for in the same transaction.
    /// </summary>
    Task<bool> TryUseAsync(EmailLinkDetails link);

    /// <summary>Marks the open links of an account as used, so that none works. The caller has locked the account.</summary>
    Task UseAllAsync(Guid accountId, EmailLinkPurpose purpose);
}
