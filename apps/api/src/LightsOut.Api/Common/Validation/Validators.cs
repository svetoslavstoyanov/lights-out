using System.Reflection;
using FluentValidation;

namespace LightsOut.Api.Common.Validation;

/// <summary>
/// A validator gives each rule its code with <c>WithErrorCode</c>. The rules that need a value are
/// <c>DependentRules</c> of <see cref="IsGiven"/>, so that <c>required</c> comes alone.
/// </summary>
public static class Validators
{
    /// <summary>Finds every public validator. They are made once, so they keep nothing of a request.</summary>
    public static void AddValidators(this IServiceCollection services, Assembly assembly) =>
        AssemblyScanner.FindValidatorsInAssembly(assembly)
            .ForEach(found => services.AddSingleton(found.InterfaceType, found.ValidatorType));

    /// <summary>
    /// The code is <c>required</c> if the field is missing, null or empty. Unlike <c>NotEmpty</c>, it lets
    /// a text of only spaces, false and 0 through.
    /// </summary>
    public static IRuleBuilderOptions<T, TField> IsGiven<T, TField>(this IRuleBuilder<T, TField> field) =>
        field.Must(value => value is not (null or "")).WithErrorCode("required");
}
