namespace LightsOut.Api.Common.Validation;

/// <summary>
/// Describes a field of a request as required and never null. It checks nothing: the validator does, so
/// that a missing field is <c>required</c> and not a request that cannot be read.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class RequiredFieldAttribute : Attribute;

/// <summary>Describes a field as an email address. It checks nothing.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class EmailFieldAttribute : Attribute;
