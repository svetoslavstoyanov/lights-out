using FluentValidation;

namespace LightsOut.Api.Common.Validation;

/// <summary>
/// The rules of every <see cref="RequestWithEmail"/>. Its validator includes them at its end, because an
/// answer lists the email address last. The web app has its own in apps/web/src/lib/rules.ts.
/// </summary>
public sealed class EmailRules : AbstractValidator<RequestWithEmail>
{
    /// <summary>The one code unit in a readable request that .NET cannot bring into the normal form.</summary>
    internal const char NotACharacter = '\uFFFE';

    public EmailRules() =>
        RuleFor(request => request.Email).IsGiven().DependentRules(() =>
            RuleFor(request => request.Email)
                .MaximumLength(254).WithErrorCode("too_long")
                .Must(email => IsEmail(email!)).WithErrorCode("invalid_email"));

    /// <summary>
    /// Exactly one <c>@</c> with something on both sides, and no spaces, control characters or
    /// <see cref="NotACharacter"/>. The confirmation email proves the rest.
    /// </summary>
    internal static bool IsEmail(string email) =>
        email.Split('@') is [not "", not ""]
        && !email.Any(character => char.IsWhiteSpace(character) || char.IsControl(character) || character == NotACharacter);
}
