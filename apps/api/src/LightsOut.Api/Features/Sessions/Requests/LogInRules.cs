using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Sessions.Requests;

/// <summary>The web app repeats them in apps/web/src/lib/rules.ts.</summary>
public sealed class LogInRules : AbstractValidator<LogInRequest>
{
    public LogInRules()
    {
        // One that breaks the other rules for new passwords is only a wrong password.
        RuleFor(request => request.Password).IsGiven().DependentRules(() =>
            RuleFor(request => request.Password).MaximumLength(128).WithErrorCode("too_long"));
        RuleFor(request => request.StayLoggedIn).IsGiven();
        Include(new EmailRules());
    }
}
