using Microsoft.AspNetCore.Identity;

namespace LightsOut.Api.Features.Accounts.Entities;

/// <summary>
/// A player's account. <see cref="IdentityUser{TKey}.UserName"/> is the display name. Of Identity's
/// other fields, only the email address, its confirmation and the password hash are used.
/// </summary>
public class Account : IdentityUser<Guid>
{
    /// <summary>A language of the message files, such as <c>en</c>.</summary>
    public required string Language { get; set; }

    /// <summary>The latest sign-up. An unconfirmed account can be replaced by a new one.</summary>
    public DateTimeOffset SignedUpAt { get; set; }

    public DateTimeOffset TermsAcceptedAt { get; set; }

    public required string TermsVersion { get; set; }

    public required string PrivacyVersion { get; set; }
}
