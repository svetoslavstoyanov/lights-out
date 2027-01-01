using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

/// <summary>Asks for an email to this address.</summary>
public sealed class EmailRequest : RequestWithEmail;

public sealed class EmailRequestRules : AbstractValidator<EmailRequest>
{
    public EmailRequestRules() => Include(new EmailRules());
}
