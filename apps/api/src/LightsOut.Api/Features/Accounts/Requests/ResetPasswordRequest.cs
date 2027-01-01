using System.ComponentModel.DataAnnotations;
using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

public sealed class ResetPasswordRequest
{
    [RequiredField]
    [MaxLength(100)]
    public string? Token { get; init; }

    [RequiredField]
    [MinLength(12)]
    [MaxLength(128)]
    [RegularExpression("^[ -~]+$")]
    public string? Password { get; init; }
}

public sealed class ResetPasswordRules : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRules()
    {
        this.AddToken(request => request.Token);
        this.AddNewPassword(request => request.Password);
    }
}
