using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

/// <summary>
/// The sign-up form. Every field can be null, so that a missing one is <c>required</c> and not a
/// request that cannot be read. After the check, none is null.
/// </summary>
public sealed class SignUpRequest : RequestWithEmail
{
    [Required(ErrorMessage = "required")]
    [MinLength(12, ErrorMessage = "too_short")]
    [MaxLength(128, ErrorMessage = "too_long")]
    [RegularExpression("^[ -~]+$", ErrorMessage = "invalid_characters")]
    [UncommonPassword]
    public string? Password { get; init; }

    [NotEmpty(ErrorMessage = "required")]
    [MinLength(3, ErrorMessage = "too_short")]
    [MaxLength(20, ErrorMessage = "too_long")]
    [RegularExpression("^[A-Za-z0-9]+([-_][A-Za-z0-9]+)*$", ErrorMessage = "invalid_characters")]
    public string? DisplayName { get; init; }

    [NotEmpty(ErrorMessage = "required")]
    [Description("The language of the page. An unknown one becomes en.")]
    public string? Language { get; init; }

    [Required(ErrorMessage = "required")]
    [AllowedValues(true, ErrorMessage = "must_accept")]
    [Description("Must be true")]
    public bool? IsAtLeast16 { get; init; }

    [NotEmpty(ErrorMessage = "required")]
    [AllowedValues(LegalVersions.Terms, ErrorMessage = "outdated")]
    [Description("The accepted version. Must be the current one.")]
    public string? TermsVersion { get; init; }

    [NotEmpty(ErrorMessage = "required")]
    [AllowedValues(LegalVersions.Privacy, ErrorMessage = "outdated")]
    [Description("The accepted version. Must be the current one.")]
    public string? PrivacyVersion { get; init; }
}
