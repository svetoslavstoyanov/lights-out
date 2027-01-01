using System.ComponentModel.DataAnnotations;
using FluentValidation;
using LightsOut.Api.Common.Validation;
using LightsOut.Api.Features.Accounts.Entities;

namespace LightsOut.Api.Features.Accounts.Requests;

public sealed class EmailLinkCheckRequest
{
    [RequiredField]
    [MaxLength(100)]
    public string? Token { get; init; }

    // The page chooses it and not the visitor, so a missing one is a bad request like an unknown one.
    public required EmailLinkPurpose Purpose { get; init; }
}

public sealed class EmailLinkCheckRules : AbstractValidator<EmailLinkCheckRequest>
{
    public EmailLinkCheckRules() => this.AddToken(request => request.Token);
}
