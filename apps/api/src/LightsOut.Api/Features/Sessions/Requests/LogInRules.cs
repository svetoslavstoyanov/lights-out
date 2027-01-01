using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Sessions.Requests;

public sealed class LogInRules : AbstractValidator<LogInRequest>
{
    internal const int LongestPassword = 128;

    public LogInRules()
    {
        // One that breaks the other rules for new passwords is only a wrong password.
        RuleFor(request => request.Password).IsGiven().DependentRules(() =>
            RuleFor(request => request.Password).MaximumLength(LongestPassword).WithErrorCode("too_long"));
        RuleFor(request => request.StayLoggedIn).IsGiven();
        Include(new EmailRules());
    }
}
