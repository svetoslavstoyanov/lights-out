using System.ComponentModel.DataAnnotations;
using LightsOut.Api.Common.Passwords;

namespace LightsOut.Api.Common.Validation;

/// <summary>
/// The field is missing or empty. Unlike .NET's own rule, it lets text of only spaces through to the
/// other rules. .NET checks a rule of this kind first, and the others only if it is met.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class NotEmptyAttribute() : RequiredAttribute
{
    public override bool IsValid(object? value) => value is not (null or "");
}

/// <summary>
/// Exactly one <c>@</c> with something on both sides, and no spaces, control characters or
/// <see cref="NotACharacter"/>. The confirmation email proves the rest.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class EmailFormatAttribute() : ValidationAttribute("invalid_email")
{
    /// <summary>The one code unit in a readable request that .NET cannot bring into the normal form.</summary>
    internal const char NotACharacter = '\uFFFE';

    public override bool IsValid(object? value) =>
        value is not string email
        || (email.Split('@') is [not "", not ""]
            && !email.Any(character => char.IsWhiteSpace(character) || char.IsControl(character) || character == NotACharacter));
}

/// <summary>Not on the list of common passwords.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class UncommonPasswordAttribute() : ValidationAttribute("too_common")
{
    public override bool IsValid(object? value) => value is not string password || !CommonPasswords.Contains(password);
}
