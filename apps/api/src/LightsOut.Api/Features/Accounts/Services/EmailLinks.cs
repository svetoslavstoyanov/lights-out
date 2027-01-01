using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Accounts.Services;

[JsonConverter(typeof(JsonStringEnumConverter<EmailLinkState>))]
public enum EmailLinkState
{
    [JsonStringEnumMemberName("valid")]
    Valid,

    [JsonStringEnumMemberName("used")]
    Used,

    [JsonStringEnumMemberName("replaced")]
    Replaced,

    [JsonStringEnumMemberName("expired")]
    Expired,

    [JsonStringEnumMemberName("unknown")]
    Unknown,
}

/// <summary>A link that was just saved.</summary>
/// <param name="Token">For the email. Nothing else keeps it.</param>
/// <param name="Older">The links that this one replaces when its email is sent.</param>
public sealed record NewEmailLink(Guid Id, string Token, Guid[] Older);

/// <summary>
/// The links in emails. Whoever changes more than one link of an account locks the account first, with
/// <see cref="AccountLock"/>, so that nobody waits in a circle.
/// </summary>
public sealed class EmailLinks(TimeProvider time)
{
    /// <summary>
    /// Saves a new link beside the older ones. The caller has locked the account, so that a sign-up
    /// comes either before this link or after it, and then replaces it.
    /// </summary>
    public async Task<NewEmailLink> AddAsync(
        AppDbContext database, Guid accountId, EmailLinkPurpose purpose, CancellationToken cancel)
    {
        var older = await Open(database, accountId, purpose).Select(link => link.Id).ToArrayAsync(cancel);
        // 256 random bits. Only letters and digits, because some email programs end a link before a "-".
        var token = RandomNumberGenerator.GetHexString(64, lowercase: true);
        var now = time.GetUtcNow();
        var link = new EmailLink
        {
            Id = Guid.NewGuid(),
            AccountId = accountId,
            Purpose = purpose,
            TokenHash = HashOf(token),
            CreatedAt = now,
            ExpiresAt = now + (purpose == EmailLinkPurpose.ConfirmEmail ? TimeSpan.FromHours(24) : TimeSpan.FromHours(1)),
        };
        database.EmailLinks.Add(link);
        await database.SaveChangesAsync(cancel);
        return new(link.Id, token, older);
    }

    /// <summary>
    /// Replaces the links that were there before this one, and no newer one. The caller has locked the
    /// account.
    /// </summary>
    public Task ReplaceOlderAsync(AppDbContext database, NewEmailLink link)
    {
        var now = time.GetUtcNow();
        return database.EmailLinks
            .Where(one => link.Older.Contains(one.Id) && one.UsedAt == null && one.ReplacedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.ReplacedAt, now));
    }

    /// <summary>The link with this token, or null if there is none for this purpose.</summary>
    public static Task<EmailLink?> FindAsync(AppDbContext database, string token, EmailLinkPurpose purpose)
    {
        var hash = HashOf(token);
        return database.EmailLinks.AsNoTracking()
            .SingleOrDefaultAsync(link => link.TokenHash == hash && link.Purpose == purpose);
    }

    public EmailLinkState StateOf(EmailLink? link) => link switch
    {
        null => EmailLinkState.Unknown,
        { UsedAt: not null } => EmailLinkState.Used,
        { ReplacedAt: not null } => EmailLinkState.Replaced,
        _ when link.ExpiresAt <= time.GetUtcNow() => EmailLinkState.Expired,
        _ => EmailLinkState.Valid,
    };

    /// <summary>The answer for a link in any state but valid.</summary>
    public static ProblemHttpResult DoesNotWork(EmailLinkState state) =>
        ApiErrors.Problem(StatusCodes.Status400BadRequest, state switch
        {
            EmailLinkState.Unknown => "link_unknown",
            EmailLinkState.Used => "link_used",
            EmailLinkState.Replaced => "link_replaced",
            EmailLinkState.Expired => "link_expired",
            _ => throw new UnreachableException("The link still works"),
        });

    /// <summary>
    /// Uses up a link. Of several uses at the same moment, only one gets true. The caller has locked
    /// the account, and does what the link is for in the same transaction.
    /// </summary>
    public async Task<bool> TryUseAsync(AppDbContext database, EmailLink link)
    {
        var now = time.GetUtcNow();
        // In one step with its check. A second use waits here, and then the link is no longer open.
        if (await Open(database, link.AccountId, link.Purpose)
            .Where(one => one.Id == link.Id && one.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.UsedAt, now)) == 0)
        {
            return false;
        }

        // There is another one while its email is on its way. It must not work a second time.
        await UseAllAsync(database, link.AccountId, link.Purpose);
        return true;
    }

    /// <summary>Marks the open links of an account as used, so that none works. The caller has locked the account.</summary>
    public Task UseAllAsync(AppDbContext database, Guid accountId, EmailLinkPurpose purpose)
    {
        var now = time.GetUtcNow();
        return Open(database, accountId, purpose).ExecuteUpdateAsync(set => set.SetProperty(one => one.UsedAt, now));
    }

    /// <summary>Those that are neither used nor replaced. They can be too old.</summary>
    private static IQueryable<EmailLink> Open(AppDbContext database, Guid accountId, EmailLinkPurpose purpose) =>
        database.EmailLinks.Where(link =>
            link.AccountId == accountId && link.Purpose == purpose && link.UsedAt == null && link.ReplacedAt == null);

    private static byte[] HashOf(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
