using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

public sealed class ChangePasswordRequest
{
    [RequiredField]
    public string? CurrentPassword { get; init; }

    [RequiredField]
    public string? NewPassword { get; init; }
}

public sealed class ChangePasswordRules : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRules()
    {
        this.AddPassword(request => request.CurrentPassword);
        this.AddNewPassword(request => request.NewPassword);
    }
}
