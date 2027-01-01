using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

public sealed class ChangeDisplayNameRequest
{
    [RequiredField]
    public string? DisplayName { get; init; }
}

public sealed class ChangeDisplayNameRules : AbstractValidator<ChangeDisplayNameRequest>
{
    public ChangeDisplayNameRules() => this.AddDisplayName(request => request.DisplayName);
}
