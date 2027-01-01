using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

// In all requests here, the lengths and patterns in attributes only describe the field, until the web app
// states them itself. After the check of the rules, no field is null.

/// <summary>The sign-up form.</summary>
public sealed class SignUpRequest : RequestWithEmail
{
    [RequiredField]
    [MinLength(12)]
    [MaxLength(128)]
    [RegularExpression("^[ -~]+$")]
    public string? Password { get; init; }

    [RequiredField]
    [MinLength(3)]
    [MaxLength(20)]
    [RegularExpression("^[A-Za-z0-9]+([-_][A-Za-z0-9]+)*$")]
    public string? DisplayName { get; init; }

    [RequiredField]
    [Description("The language of the page. An unknown one becomes en.")]
    public string? Language { get; init; }

    [RequiredField]
    [Description("Must be true")]
    public bool? IsAtLeast16 { get; init; }

    [RequiredField]
    [Description("The accepted version. Must be the current one.")]
    public string? TermsVersion { get; init; }

    [RequiredField]
    [Description("The accepted version. Must be the current one.")]
    public string? PrivacyVersion { get; init; }
}

public sealed class SignUpRules : AbstractValidator<SignUpRequest>
{
    public SignUpRules()
    {
        this.AddNewPassword(request => request.Password);
        this.AddDisplayName(request => request.DisplayName);
        RuleFor(request => request.Language).IsGiven();
        RuleFor(request => request.IsAtLeast16).IsGiven().DependentRules(() =>
            RuleFor(request => request.IsAtLeast16).Equal(true).WithErrorCode("must_accept"));
        RuleFor(request => request.TermsVersion).IsGiven().DependentRules(() =>
            RuleFor(request => request.TermsVersion).Equal(LegalVersions.Terms).WithErrorCode("outdated"));
        RuleFor(request => request.PrivacyVersion).IsGiven().DependentRules(() =>
            RuleFor(request => request.PrivacyVersion).Equal(LegalVersions.Privacy).WithErrorCode("outdated"));
        Include(new EmailRules());
    }
}
