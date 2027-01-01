using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Sessions.Requests;

/// <summary>The login form. After the check of <see cref="LogInRules"/>, no field is null.</summary>
public sealed class LogInRequest : RequestWithEmail
{
    [RequiredField]
    public string? Password { get; init; }

    [RequiredField]
    public bool? StayLoggedIn { get; init; }
}
