using System.Net;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>The emails about accounts. Each method only adds a job, so it takes the same time in every case.</summary>
public interface IAccountEmails
{
    /// <summary>The email after a sign-up, which already took its place in the limit of the address.</summary>
    /// <param name="email">The normalised address.</param>
    /// <param name="hadConfirmedAccount">Whether the sign-up found a confirmed account, and so did not change it.</param>
    /// <param name="visitor">Who signed up.</param>
    void AddSignedUp(string email, bool hadConfirmedAccount, IPAddress visitor);

    /// <summary>A new confirmation link, if there is an unconfirmed account.</summary>
    /// <param name="email">The normalised address.</param>
    /// <param name="visitor">Who asked for it.</param>
    void AddConfirmation(string email, IPAddress visitor);

    /// <summary>
    /// A link to reset the password. An unconfirmed account gets the way to sign up again instead, and
    /// an unknown address nothing.
    /// </summary>
    /// <param name="email">The normalised address.</param>
    /// <param name="visitor">Who asked for it.</param>
    void AddPasswordReset(string email, IPAddress visitor);

    /// <summary>The notice after a reset or change. It has no limit, so that nobody can use one up to hide it.</summary>
    /// <param name="accountId">Not the address, which a new account may have by the next try.</param>
    /// <param name="visitor">Who set the new password.</param>
    void AddPasswordChanged(Guid accountId, IPAddress visitor);

    /// <summary>
    /// The final email, once the deletion is saved. It has no limit either. Until its last try, the job
    /// keeps the address and the language in memory, and nothing else of the account.
    /// </summary>
    /// <param name="email">The address as the player wrote it, not the normalised one.</param>
    /// <param name="language">The language of the account.</param>
    void AddAccountDeleted(string email, string language);
}
