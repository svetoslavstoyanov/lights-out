using System.ComponentModel.DataAnnotations;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

/// <summary>
/// Sets a new display name. The field can be null, so that a missing one is <c>required</c>. After the
/// check, it is not null.
/// </summary>
public sealed class ChangeDisplayNameRequest
{
    // The same rules as in SignUpRequest.
    [NotEmpty(ErrorMessage = "required")]
    [MinLength(3, ErrorMessage = "too_short")]
    [MaxLength(20, ErrorMessage = "too_long")]
    [RegularExpression("^[A-Za-z0-9]+([-_][A-Za-z0-9]+)*$", ErrorMessage = "invalid_characters")]
    public string? DisplayName { get; init; }
}
