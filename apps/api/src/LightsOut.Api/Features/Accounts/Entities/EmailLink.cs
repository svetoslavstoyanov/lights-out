using System.Text.Json.Serialization;
using LightsOut.Api.Common;

namespace LightsOut.Api.Features.Accounts.Entities;

[JsonConverter(typeof(ExactEnumConverter<EmailLinkPurpose>))]
public enum EmailLinkPurpose
{
    [JsonStringEnumMemberName("confirmEmail")]
    ConfirmEmail,

    [JsonStringEnumMemberName("resetPassword")]
    ResetPassword,
}

/// <summary>A link in an email that works once. The link has the token, and the database only its hash.</summary>
public class EmailLink
{
    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    public EmailLinkPurpose Purpose { get; set; }

    /// <summary>SHA-256 of the token.</summary>
    public required byte[] TokenHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? UsedAt { get; set; }

    /// <summary>When a newer link or a new sign-up took its place.</summary>
    public DateTimeOffset? ReplacedAt { get; set; }
}
