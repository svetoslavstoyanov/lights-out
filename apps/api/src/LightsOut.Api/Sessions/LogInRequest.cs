using System.ComponentModel.DataAnnotations;
using LightsOut.Api.Accounts;

namespace LightsOut.Api.Sessions;

/// <summary>
/// The login form. A field that can be null is <c>required</c> when it is missing. After the check, it
/// is not null.
/// </summary>
public sealed class LogInRequest
{
    // The same rules as in SignUpRequest.
    [NotEmpty(ErrorMessage = "required")]
    [MaxLength(254, ErrorMessage = "too_long")]
    [EmailFormat]
    public string? Email { get; init => field = value?.Trim(' ').Normalize(); }

    // One that breaks the other rules for new passwords is only a wrong password.
    [NotEmpty(ErrorMessage = "required")]
    [MaxLength(128, ErrorMessage = "too_long")]
    public string? Password { get; init; }

    [Required(ErrorMessage = "required")]
    public bool? StayLoggedIn { get; init; }
}
