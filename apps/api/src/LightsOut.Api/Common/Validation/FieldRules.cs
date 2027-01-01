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

/// <inheritdoc cref="EmailRules.IsEmail"/>
[AttributeUsage(AttributeTargets.Property)]
public sealed class EmailFormatAttribute() : ValidationAttribute("invalid_email")
{
    public override bool IsValid(object? value) => value is not string email || EmailRules.IsEmail(email);
}

/// <summary>Not on the list of common passwords.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class UncommonPasswordAttribute() : ValidationAttribute("too_common")
{
    public override bool IsValid(object? value) => value is not string password || !CommonPasswords.Contains(password);
}
