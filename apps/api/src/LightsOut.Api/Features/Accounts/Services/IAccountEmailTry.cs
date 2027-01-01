using LightsOut.Api.Common.Email;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>
/// One try of a job from <see cref="IAccountEmails"/>. It looks up the account again, because it may have
/// changed since the request, and sends nothing if the email no longer fits it.
/// </summary>
public interface IAccountEmailTry
{
    Task SendAccountExistsAsync(EmailJob job, string email, CancellationToken cancel);

    Task SendConfirmationAsync(EmailJob job, string email, CancellationToken cancel);

    Task SendPasswordResetAsync(EmailJob job, string email, CancellationToken cancel);

    Task SendPasswordChangedAsync(EmailJob job, Guid accountId, CancellationToken cancel);
}
