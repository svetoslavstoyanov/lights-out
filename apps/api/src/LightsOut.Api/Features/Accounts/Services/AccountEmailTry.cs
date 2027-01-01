using LightsOut.Api.Common.Email;
using LightsOut.Api.Common.Settings;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Features.Accounts.Services;

public sealed class AccountEmailTry(
    ITransactions transactions,
    IAccountRepository accounts,
    IEmailLinkService links,
    IEmailLinkRepository linkRows,
    EmailSender sender,
    EmailLimits limits,
    IOptions<ApiSettings> settings) : IAccountEmailTry
{
    public async Task SendAccountExistsAsync(EmailJob job, string email, CancellationToken cancel)
    {
        if (await accounts.FindAsync(email, cancel) is { EmailConfirmed: true } account)
        {
            await sender.SendAsync(
                job,
                EmailKind.AccountExists,
                account.Email,
                account.Language,
                new Dictionary<string, string> { ["logInLink"] = LinkTo("/log-in"), ["resetLink"] = LinkTo("/forgot-password") },
                cancel);
        }
    }

    public async Task SendConfirmationAsync(EmailJob job, string email, CancellationToken cancel)
    {
        AccountState account;
        NewEmailLink link;
        await using (var transaction = await transactions.BeginAsync(cancel))
        {
            if (await accounts.LockAsync(email, cancel) is not { EmailConfirmed: false } unconfirmed
                // A sign-up has its place already, in a limit of its own.
                || !await job.TryTakePlaceAsync(limits.NewLinks, email, unconfirmed.Id))
            {
                return;
            }

            account = unconfirmed;
            link = await links.AddAsync(account.Id, EmailLinkPurpose.ConfirmEmail, cancel);
            await transaction.CommitAsync(cancel);
        }

        await SendLinkAsync(
            job,
            EmailKind.Confirm,
            account,
            link,
            new Dictionary<string, string>
            {
                ["displayName"] = account.DisplayName,
                ["link"] = LinkTo($"/confirm-email?token={link.Token}"),
            },
            cancel);
    }

    public async Task SendPasswordResetAsync(EmailJob job, string email, CancellationToken cancel)
    {
        AccountState account;
        NewEmailLink? link = null;
        await using (var transaction = await transactions.BeginAsync(cancel))
        {
            if (await accounts.LockAsync(email, cancel) is not { } found
                || !await job.TryTakePlaceAsync(limits.Resets, email, found.Id))
            {
                return;
            }

            account = found;
            if (account.EmailConfirmed)
            {
                link = await links.AddAsync(account.Id, EmailLinkPurpose.ResetPassword, cancel);
            }

            await transaction.CommitAsync(cancel);
        }

        if (link is null)
        {
            await sender.SendAsync(
                job,
                EmailKind.FinishSignUp,
                account.Email,
                account.Language,
                new Dictionary<string, string> { ["signUpLink"] = LinkTo("/sign-up") },
                cancel);
            return;
        }

        await SendLinkAsync(
            job,
            EmailKind.PasswordReset,
            account,
            link,
            new Dictionary<string, string> { ["link"] = LinkTo($"/reset-password?token={link.Token}") },
            cancel);
    }

    public async Task SendPasswordChangedAsync(EmailJob job, Guid accountId, CancellationToken cancel)
    {
        if (await accounts.FindAsync(accountId, cancel) is { } account)
        {
            await sender.SendAsync(
                job,
                EmailKind.PasswordChanged,
                account.Email,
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
        EmailJob job,
        EmailKind kind,
        AccountState account,
        NewEmailLink link,
        IReadOnlyDictionary<string, string> values,
        CancellationToken cancel)
    {
        try
        {
            await sender.SendAsync(job, kind, account.Email, account.Language, values, cancel);
        }
        catch
        {
            // Also while the API stops, so without its signal. The older links keep working.
            await linkRows.DeleteAsync(link.Id);
            throw;
        }

        // What used or replaced links during the sending has dealt with all of them, so none
        // is left here.
        await using var end = await transactions.BeginAsync(CancellationToken.None);
        await accounts.LockAsync(account.NormalizedEmail, CancellationToken.None);
        await links.ReplaceOlderAsync(link);
        await end.CommitAsync(CancellationToken.None);
    }

    private string LinkTo(string page) => settings.Value.WebUrl + page;
}
