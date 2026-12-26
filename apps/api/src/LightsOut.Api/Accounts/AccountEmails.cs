using System.Net;
using LightsOut.Api.Data;
using LightsOut.Api.Email;
using LightsOut.Api.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Accounts;

/// <summary>
/// The jobs of the emails about accounts. A request only adds one. Each try of a job looks up the
/// account again, because it may have changed since.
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

    private async Task SendAccountExistsAsync(EmailJob job, string email, CancellationToken cancel)
    {
        await using var database = await databases.CreateDbContextAsync(cancel);
        if (await database.Users.SingleOrDefaultAsync(one => one.NormalizedEmail == email, cancel) is { EmailConfirmed: true } account)
        {
            await sender.SendAsync(
                job,
                EmailKind.AccountExists,
                account,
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
                || !await job.TryTakePlaceAsync(limits.NewLinks, unconfirmed))
            {
                return;
            }

            account = unconfirmed;
            link = await links.AddAsync(database, account.Id, EmailLinkPurpose.ConfirmEmail, cancel);
            await transaction.CommitAsync(cancel);
        }

        try
        {
            await sender.SendAsync(
                job,
                EmailKind.Confirm,
                account,
                new Dictionary<string, string>
                {
                    ["displayName"] = account.UserName!,
                    ["link"] = LinkTo($"/confirm-email?token={link.Token}"),
                },
                cancel);
        }
        catch
        {
            // Also while the API stops, so without its signal. The older links keep working.
            await database.EmailLinks.Where(one => one.Id == link.Id).ExecuteDeleteAsync(CancellationToken.None);
            throw;
        }

        // A sign-up or a confirmation during the sending has dealt with all links, so none is left here.
        await using var end = await database.Database.BeginTransactionAsync(CancellationToken.None);
        await database.LockAccountAsync(email, CancellationToken.None);
        await links.ReplaceOlderAsync(database, link);
        await end.CommitAsync(CancellationToken.None);
    }

    private string LinkTo(string page) => settings.Value.WebUrl + page;
}
