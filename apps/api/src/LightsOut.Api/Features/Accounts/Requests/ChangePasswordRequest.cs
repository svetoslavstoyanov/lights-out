using System.ComponentModel.DataAnnotations;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

/// <summary>
/// Sets a new password. Both fields can be null, so that a missing one is <c>required</c>. After the
/// check, neither is null.
/// </summary>
public sealed class ChangePasswordRequest
{
    // One that breaks the other rules for new passwords is only a wrong password.
    [NotEmpty(ErrorMessage = "required")]
    [MaxLength(128, ErrorMessage = "too_long")]
    public string? CurrentPassword { get; init; }

    // The same rules as in SignUpRequest.
    [Required(ErrorMessage = "required")]
    [MinLength(12, ErrorMessage = "too_short")]
    [MaxLength(128, ErrorMessage = "too_long")]
    [RegularExpression("^[ -~]+$", ErrorMessage = "invalid_characters")]
    [UncommonPassword]
    public string? NewPassword { get; init; }
}
