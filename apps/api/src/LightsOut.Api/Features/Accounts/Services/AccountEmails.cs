using System.Net;
using LightsOut.Api.Common.Email;
using LightsOut.Api.Common.Settings;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>
/// The jobs of the emails about accounts. A request only adds one. Each try of a job looks up the
/// account again, because it may have changed since. Only the final email has no account any more.
/// </summary>
public sealed class AccountEmails(
    EmailJobs queue,
    EmailSender sender,
    EmailLimits limits,
    EmailLinks links,
    IDbContextFactory<AppDbContext> databases,
    IOptions<ApiSettings> settings)
{
    /// <summary>The email after a sign-up, which already took its place in the limit of the address.</summary>
    /// <param name="email">The normalised address.</param>
    /// <param name="hadConfirmedAccount">Whether the sign-up found a confirmed account, and so did not change it.</param>
    /// <param name="visitor">Who signed up.</param>
    public void AddSignedUp(string email, bool hadConfirmedAccount, IPAddress visitor) =>
        queue.Add(hadConfirmedAccount
            ? new EmailJob(EmailKind.AccountExists, visitor, (job, cancel) => SendAccountExistsAsync(job, email, cancel)) { HasPlace = true }
            : new EmailJob(EmailKind.Confirm, visitor, (job, cancel) => SendConfirmationAsync(job, email, cancel)) { HasPlace = true });

    /// <summary>A new confirmation link, if there is an unconfirmed account.</summary>
    /// <param name="email">The normalised address.</param>
    /// <param name="visitor">Who asked for it.</param>
    public void AddConfirmation(string email, IPAddress visitor) =>
        queue.Add(new EmailJob(EmailKind.Confirm, visitor, (job, cancel) => SendConfirmationAsync(job, email, cancel)));

    /// <summary>
    /// A link to reset the password. An unconfirmed account gets the way to sign up again instead, and
    /// an unknown address nothing.
    /// </summary>
    /// <param name="email">The normalised address.</param>
    /// <param name="visitor">Who asked for it.</param>
    public void AddPasswordReset(string email, IPAddress visitor) =>
        queue.Add(new EmailJob(EmailKind.PasswordReset, visitor, (job, cancel) => SendPasswordResetAsync(job, email, cancel)));

    /// <summary>The notice after a reset or change. It has no limit, so that nobody can use one up to hide it.</summary>
    /// <param name="accountId">Not the address, which a new account may have by the next try.</param>
    /// <param name="visitor">Who set the new password.</param>
    public void AddPasswordChanged(Guid accountId, IPAddress visitor) =>
        queue.Add(new EmailJob(EmailKind.PasswordChanged, visitor, (job, cancel) => SendPasswordChangedAsync(job, accountId, cancel)));

    /// <summary>
    /// The final email, once the deletion is saved. It has no limit either. Until its last try, the job
    /// keeps the address and the language in memory, and nothing else of the account.
    /// </summary>
    /// <param name="email">The address as the player wrote it, not the normalised one.</param>
    /// <param name="language">The language of the account.</param>
    public void AddAccountDeleted(string email, string language) =>
        // Only a limit needs the visitor, so the job does not keep the IP address.
        queue.Add(new EmailJob(EmailKind.AccountDeleted, IPAddress.None, (job, cancel) =>
            sender.SendAsync(job, EmailKind.AccountDeleted, email, language, new Dictionary<string, string>(), cancel)));

    private async Task SendAccountExistsAsync(EmailJob job, string email, CancellationToken cancel)
    {
        await using var database = await databases.CreateDbContextAsync(cancel);
        if (await database.Users.SingleOrDefaultAsync(one => one.NormalizedEmail == email, cancel) is { EmailConfirmed: true } account)
        {
            await sender.SendAsync(
                job,
                EmailKind.AccountExists,
                account.Email!,
                account.Language,
                new Dictionary<string, string> { ["logInLink"] = LinkTo("/log-in"), ["resetLink"] = LinkTo("/forgot-password") },
                cancel);
        }
    }

    private async Task SendConfirmationAsync(EmailJob job, string email, CancellationToken cancel)
    {
        await using var database = await databases.CreateDbContextAsync(cancel);
        Account account;
        NewEmailLink link;
        await using (var transaction = await database.Database.BeginTransactionAsync(cancel))
        {
            if (await database.LockAccountAsync(email, cancel) is not { EmailConfirmed: false } unconfirmed
                // A sign-up has its place already, in a limit of its own.
                || !await job.TryTakePlaceAsync(limits.NewLinks, email, unconfirmed.Id))
            {
                return;
            }

            account = unconfirmed;
            link = await links.AddAsync(database, account.Id, EmailLinkPurpose.ConfirmEmail, cancel);
            await transaction.CommitAsync(cancel);
        }

        await SendLinkAsync(
            database,
            job,
            EmailKind.Confirm,
            account,
            link,
            new Dictionary<string, string>
            {
                ["displayName"] = account.UserName!,
                ["link"] = LinkTo($"/confirm-email?token={link.Token}"),
            },
            cancel);
    }

    private async Task SendPasswordResetAsync(EmailJob job, string email, CancellationToken cancel)
    {
        await using var database = await databases.CreateDbContextAsync(cancel);
        Account account;
        NewEmailLink? link = null;
        await using (var transaction = await database.Database.BeginTransactionAsync(cancel))
        {
            if (await database.LockAccountAsync(email, cancel) is not { } found
                || !await job.TryTakePlaceAsync(limits.Resets, email, found.Id))
            {
                return;
            }

            account = found;
            if (account.EmailConfirmed)
            {
                link = await links.AddAsync(database, account.Id, EmailLinkPurpose.ResetPassword, cancel);
            }

            await transaction.CommitAsync(cancel);
        }

        if (link is null)
        {
            await sender.SendAsync(
                job,
                EmailKind.FinishSignUp,
                account.Email!,
                account.Language,
                new Dictionary<string, string> { ["signUpLink"] = LinkTo("/sign-up") },
                cancel);
            return;
        }

        await SendLinkAsync(
            database,
            job,
            EmailKind.PasswordReset,
            account,
            link,
            new Dictionary<string, string> { ["link"] = LinkTo($"/reset-password?token={link.Token}") },
            cancel);
    }

    private async Task SendPasswordChangedAsync(EmailJob job, Guid accountId, CancellationToken cancel)
    {
        await using var database = await databases.CreateDbContextAsync(cancel);
        if (await database.Users.SingleOrDefaultAsync(one => one.Id == accountId, cancel) is { } account)
        {
            await sender.SendAsync(
                job,
                EmailKind.PasswordChanged,
                account.Email!,
                account.Language,
                new Dictionary<string, string> { ["resetLink"] = LinkTo("/forgot-password") },
                cancel);
        }
    }

    /// <summary>
    /// Sends the email with a link that was just saved. The link takes the place of the older ones only
    /// when the mail server has accepted the email, and is deleted if it does not.
    /// </summary>
    private async Task SendLinkAsync(
        AppDbContext database,
        EmailJob job,
        EmailKind kind,
        Account account,
        NewEmailLink link,
        IReadOnlyDictionary<string, string> values,
        CancellationToken cancel)
    {
        try
        {
            await sender.SendAsync(job, kind, account.Email!, account.Language, values, cancel);
        }
        catch
        {
            // Also while the API stops, so without its signal. The older links keep working.
            await database.EmailLinks.Where(one => one.Id == link.Id).ExecuteDeleteAsync(CancellationToken.None);
            throw;
        }

        // What used or replaced links during the sending has dealt with all of them, so none is left here.
        await using var end = await database.Database.BeginTransactionAsync(CancellationToken.None);
        await database.LockAccountAsync(account.NormalizedEmail!, CancellationToken.None);
        await links.ReplaceOlderAsync(database, link);
        await end.CommitAsync(CancellationToken.None);
    }

    private string LinkTo(string page) => settings.Value.WebUrl + page;
}
