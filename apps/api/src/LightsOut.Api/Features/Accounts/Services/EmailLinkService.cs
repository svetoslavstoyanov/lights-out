using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Features.Accounts.Services;

public sealed class EmailLinkService(IEmailLinkRepository links, TimeProvider time) : IEmailLinkService
{
    public async Task<NewEmailLink> AddAsync(Guid accountId, EmailLinkPurpose purpose, CancellationToken cancel)
    {
        var older = await links.FindOpenAsync(accountId, purpose, cancel);
        // 256 random bits. Only letters and digits, because some email programs end a link before a "-".
        var token = RandomNumberGenerator.GetHexString(64, lowercase: true);
        var now = time.GetUtcNow();
        var expiresAt = now + (purpose == EmailLinkPurpose.ConfirmEmail ? TimeSpan.FromHours(24) : TimeSpan.FromHours(1));
        var id = Guid.NewGuid();
        await links.AddAsync(
            new(id, accountId, purpose, expiresAt, UsedAt: null, ReplacedAt: null), HashOf(token), now, cancel);
        return new(id, token, older);
    }

    public Task ReplaceOlderAsync(NewEmailLink link) => links.ReplaceOpenAsync(link.Older, time.GetUtcNow());

    public async Task<(EmailLinkDetails? Link, EmailLinkState State)> FindAsync(string token, EmailLinkPurpose purpose)
    {
        var link = await links.FindAsync(HashOf(token), purpose);
        return (link, StateOf(link));
    }

    public async Task<EmailLinkState> CheckAsync(string token, EmailLinkPurpose purpose) =>
        (await FindAsync(token, purpose)).State;

    public async Task<bool> TryUseAsync(EmailLinkDetails link)
    {
        var now = time.GetUtcNow();
        if (!await links.TryUseAsync(link, now))
        {
            return false;
        }

        // There is another one while its email is on its way. It must not work a second time.
        await links.UseOpenAsync(link.AccountId, link.Purpose, now);
        return true;
    }

    public Task UseAllAsync(Guid accountId, EmailLinkPurpose purpose) =>
        links.UseOpenAsync(accountId, purpose, time.GetUtcNow());

    /// <summary>The answer for a link in any state but valid.</summary>
    internal static ProblemHttpResult DoesNotWork(EmailLinkState state) =>
        ApiErrors.Problem(StatusCodes.Status400BadRequest, state switch
        {
            EmailLinkState.Unknown => "link_unknown",
            EmailLinkState.Used => "link_used",
            EmailLinkState.Replaced => "link_replaced",
            EmailLinkState.Expired => "link_expired",
            _ => throw new UnreachableException("The link still works"),
        });

    public EmailLinkState StateOf(EmailLinkDetails? link) => link switch
    {
        null => EmailLinkState.Unknown,
        { UsedAt: not null } => EmailLinkState.Used,
        { ReplacedAt: not null } => EmailLinkState.Replaced,
        _ when link.ExpiresAt <= time.GetUtcNow() => EmailLinkState.Expired,
        _ => EmailLinkState.Valid,
    };

    private static byte[] HashOf(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
