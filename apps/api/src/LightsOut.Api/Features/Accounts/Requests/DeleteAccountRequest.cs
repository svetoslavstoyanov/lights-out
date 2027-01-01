using System.ComponentModel.DataAnnotations;
using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

public sealed class DeleteAccountRequest
{
    [RequiredField]
    [MaxLength(128)]
    public string? Password { get; init; }
}

public sealed class DeleteAccountRules : AbstractValidator<DeleteAccountRequest>
{
    public DeleteAccountRules() => this.AddPassword(request => request.Password);
}
