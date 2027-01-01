using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Accounts;

/// <summary>
/// A request with an email address. The address has the same rules and the same form in all of them, so
/// that a player who could sign up with it can also log in and ask for emails with it.
/// </summary>
public abstract class RequestWithEmail
{
    // In the normal form of Unicode, in which addresses are compared and which can be longer.
    [JsonPropertyOrder(-1)]
    [NotEmpty(ErrorMessage = "required")]
    [MaxLength(254, ErrorMessage = "too_long")]
    [EmailFormat]
    public string? Email { get; init => field = Normalize(value?.Trim(' ')); }

    // An address with U+FFFE has no normal form: .NET would throw. EmailFormat refuses it as it came.
    private static string? Normalize(string? email) =>
        email?.Contains(EmailFormatAttribute.NotACharacter) == true ? email : email?.Normalize();
}
