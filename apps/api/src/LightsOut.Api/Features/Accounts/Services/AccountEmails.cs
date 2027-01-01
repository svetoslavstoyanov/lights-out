using System.Net;
using LightsOut.Api.Common.Email;

namespace LightsOut.Api.Features.Accounts.Services;

public sealed class AccountEmails(EmailJobs queue, EmailSender sender, IServiceScopeFactory scopes) : IAccountEmails
{
    public void AddSignedUp(string email, bool hadConfirmedAccount, IPAddress visitor) =>
        queue.Add(hadConfirmedAccount
            ? new EmailJob(EmailKind.AccountExists, visitor, InScope((one, job, cancel) => one.SendAccountExistsAsync(job, email, cancel))) { HasPlace = true }
            : new EmailJob(EmailKind.Confirm, visitor, InScope((one, job, cancel) => one.SendConfirmationAsync(job, email, cancel))) { HasPlace = true });

    public void AddConfirmation(string email, IPAddress visitor) =>
        queue.Add(new EmailJob(EmailKind.Confirm, visitor, InScope((one, job, cancel) => one.SendConfirmationAsync(job, email, cancel))));

    public void AddPasswordReset(string email, IPAddress visitor) =>
        queue.Add(new EmailJob(EmailKind.PasswordReset, visitor, InScope((one, job, cancel) => one.SendPasswordResetAsync(job, email, cancel))));

    public void AddPasswordChanged(Guid accountId, IPAddress visitor) =>
        queue.Add(new EmailJob(EmailKind.PasswordChanged, visitor, InScope((one, job, cancel) => one.SendPasswordChangedAsync(job, accountId, cancel))));

    public void AddAccountDeleted(string email, string language) =>
        // Only a limit needs the visitor, so the job does not keep the IP address.
        queue.Add(new EmailJob(EmailKind.AccountDeleted, IPAddress.None, (job, cancel) =>
            sender.SendAsync(job, EmailKind.AccountDeleted, email, language, new Dictionary<string, string>(), cancel)));

    /// <summary>Gives each try of a job a scope of its own, and so a database context that knows nothing old.</summary>
    private Func<EmailJob, CancellationToken, Task> InScope(Func<IAccountEmailTry, EmailJob, CancellationToken, Task> send) =>
        async (job, cancel) =>
        {
            await using var scope = scopes.CreateAsyncScope();
            await send(scope.ServiceProvider.GetRequiredService<IAccountEmailTry>(), job, cancel);
        };
}
