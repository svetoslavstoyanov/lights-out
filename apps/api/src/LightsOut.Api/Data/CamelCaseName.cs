using System.Text.Json;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LightsOut.Api.Data;

/// <summary>Stores a value of an enum as text, such as <c>confirmEmail</c>.</summary>
public sealed class CamelCaseName<TEnum>() : ValueConverter<TEnum, string>(
    value => JsonNamingPolicy.CamelCase.ConvertName(value.ToString()),
    text => Enum.Parse<TEnum>(text, true))
    where TEnum : struct, Enum;
