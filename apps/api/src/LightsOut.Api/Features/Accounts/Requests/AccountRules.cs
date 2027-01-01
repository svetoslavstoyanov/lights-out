using System.Linq.Expressions;
using FluentValidation;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

/// <summary>
/// The rules of fields that several requests have. Whoever changes one also changes it in
/// apps/web/src/lib/rules.ts.
/// </summary>
internal static class AccountRules
{
    // Without the end of the text as "$", which also fits before a last line break.
    private const string PrintableAscii = @"^[ -~]+\z";
    private const string NameCharacters = @"^[A-Za-z0-9]+([-_][A-Za-z0-9]+)*\z";

    /// <summary>A new password. Unlike every other field, one of only spaces counts as missing.</summary>
    public static void AddNewPassword<T>(this AbstractValidator<T> validator, Expression<Func<T, string?>> field) =>
        validator.RuleFor(field).Must(password => !string.IsNullOrWhiteSpace(password)).WithErrorCode("required")
            .DependentRules(() => validator.RuleFor(field)
                .MinimumLength(12).WithErrorCode("too_short")
                .MaximumLength(128).WithErrorCode("too_long")
                .Matches(PrintableAscii).WithErrorCode("invalid_characters")
                .Must(password => !CommonPasswords.Contains(password!)).WithErrorCode("too_common"));

    /// <summary>The password of an account. One that breaks the other rules for new ones is only a wrong password.</summary>
    public static void AddPassword<T>(this AbstractValidator<T> validator, Expression<Func<T, string?>> field) =>
        validator.AddText(field, longest: 128);

    /// <summary>The token of a link in an email.</summary>
    public static void AddToken<T>(this AbstractValidator<T> validator, Expression<Func<T, string?>> field) =>
        validator.AddText(field, longest: 100);

    public static void AddDisplayName<T>(this AbstractValidator<T> validator, Expression<Func<T, string?>> field) =>
        validator.RuleFor(field).IsGiven().DependentRules(() => validator.RuleFor(field)
            .MinimumLength(3).WithErrorCode("too_short")
            .MaximumLength(20).WithErrorCode("too_long")
            .Matches(NameCharacters).WithErrorCode("invalid_characters"));

    private static void AddText<T>(this AbstractValidator<T> validator, Expression<Func<T, string?>> field, int longest) =>
        validator.RuleFor(field).IsGiven().DependentRules(() =>
            validator.RuleFor(field).MaximumLength(longest).WithErrorCode("too_long"));
}
