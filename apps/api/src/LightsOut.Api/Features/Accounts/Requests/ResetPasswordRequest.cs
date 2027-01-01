using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

public sealed class ResetPasswordRequest
{
    [RequiredField]
    public string? Token { get; init; }

    [RequiredField]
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
