using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

public sealed class DeleteAccountRequest
{
    [RequiredField]
    public string? Password { get; init; }
}

public sealed class DeleteAccountRules : AbstractValidator<DeleteAccountRequest>
{
    public DeleteAccountRules() => this.AddPassword(request => request.Password);
}
