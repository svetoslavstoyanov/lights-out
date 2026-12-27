using System.ComponentModel.DataAnnotations;

namespace LightsOut.Api.Accounts;

// A field that can be null is "required" when it is missing. After the check, it is not null.

/// <summary>Asks for an email to this address.</summary>
public sealed class EmailRequest
{
    // The same rules as in SignUpRequest.
    [NotEmpty(ErrorMessage = "required")]
    [MaxLength(254, ErrorMessage = "too_long")]
    [EmailFormat]
    public string? Email { get; init => field = value?.Trim(' ').Normalize(); }
}

public sealed class EmailLinkCheckRequest
{
    [NotEmpty(ErrorMessage = "required")]
    [MaxLength(100, ErrorMessage = "too_long")]
    public string? Token { get; init; }

    // The page chooses it and not the visitor, so a missing one is a bad request like an unknown one.
    public required EmailLinkPurpose Purpose { get; init; }
}

public sealed class ConfirmEmailRequest
{
    [NotEmpty(ErrorMessage = "required")]
    [MaxLength(100, ErrorMessage = "too_long")]
    public string? Token { get; init; }

    // One that breaks the other rules for new passwords is only a wrong password.
    [NotEmpty(ErrorMessage = "required")]
    [MaxLength(128, ErrorMessage = "too_long")]
    public string? Password { get; init; }
}

public sealed class ResetPasswordRequest
{
    [NotEmpty(ErrorMessage = "required")]
    [MaxLength(100, ErrorMessage = "too_long")]
    public string? Token { get; init; }

    // The same rules as in SignUpRequest.
    [Required(ErrorMessage = "required")]
    [MinLength(12, ErrorMessage = "too_short")]
    [MaxLength(128, ErrorMessage = "too_long")]
    [RegularExpression("^[ -~]+$", ErrorMessage = "invalid_characters")]
    [UncommonPassword]
    public string? Password { get; init; }
}

public sealed record EmailLinkCheck(EmailLinkState State);
