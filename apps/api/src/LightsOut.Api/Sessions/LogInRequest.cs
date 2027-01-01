using System.ComponentModel.DataAnnotations;
using LightsOut.Api.Accounts;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Sessions;

/// <summary>
/// The login form. A field that can be null is <c>required</c> when it is missing. After the check, it
/// is not null.
/// </summary>
public sealed class LogInRequest : RequestWithEmail
{
    // One that breaks the other rules for new passwords is only a wrong password.
    [NotEmpty(ErrorMessage = "required")]
    [MaxLength(128, ErrorMessage = "too_long")]
    public string? Password { get; init; }

    [Required(ErrorMessage = "required")]
    public bool? StayLoggedIn { get; init; }
}
