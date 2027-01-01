using System.ComponentModel.DataAnnotations;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

/// <summary>
/// Confirms a deletion. The password can be null, so that a missing one is <c>required</c>. After the
/// check, it is not null.
/// </summary>
public sealed class DeleteAccountRequest
{
    // One that breaks the other rules for new passwords is only a wrong password.
    [NotEmpty(ErrorMessage = "required")]
    [MaxLength(128, ErrorMessage = "too_long")]
    public string? Password { get; init; }
}
