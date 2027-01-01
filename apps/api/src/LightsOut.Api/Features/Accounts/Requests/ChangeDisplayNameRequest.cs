using System.ComponentModel.DataAnnotations;
using FluentValidation;
using LightsOut.Api.Common.Validation;

namespace LightsOut.Api.Features.Accounts.Requests;

public sealed class ChangeDisplayNameRequest
{
    [RequiredField]
    [MinLength(3)]
    [MaxLength(20)]
    [RegularExpression("^[A-Za-z0-9]+([-_][A-Za-z0-9]+)*$")]
    public string? DisplayName { get; init; }
}

public sealed class ChangeDisplayNameRules : AbstractValidator<ChangeDisplayNameRequest>
{
    public ChangeDisplayNameRules() => this.AddDisplayName(request => request.DisplayName);
}
