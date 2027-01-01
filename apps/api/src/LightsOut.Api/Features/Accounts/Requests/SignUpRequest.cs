using System.ComponentModel;
using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

// In all requests here, no field is null after the check of the rules.

/// <summary>The sign-up form.</summary>
public sealed class SignUpRequest : RequestWithEmail
{
    [RequiredField]
    public string? Password { get; init; }

    [RequiredField]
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
