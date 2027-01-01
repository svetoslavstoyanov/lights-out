using System.ComponentModel.DataAnnotations;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Sessions.Requests;

/// <summary>The login form. After the check of <see cref="LogInRules"/>, no field is null.</summary>
public sealed class LogInRequest : RequestWithEmail
{
    [RequiredField]
    // Only describes the field, until the web app states the lengths itself.
    [MaxLength(LogInRules.LongestPassword)]
    public string? Password { get; init; }

    [RequiredField]
    public bool? StayLoggedIn { get; init; }
}
