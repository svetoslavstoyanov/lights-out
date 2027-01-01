using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

public sealed class ConfirmEmailRequest
{
    [RequiredField]
    public string? Token { get; init; }

    [RequiredField]
    public string? Password { get; init; }
}

public sealed class ConfirmEmailRules : AbstractValidator<ConfirmEmailRequest>
{
    public ConfirmEmailRules()
    {
        this.AddToken(request => request.Token);
        this.AddPassword(request => request.Password);
    }
}
