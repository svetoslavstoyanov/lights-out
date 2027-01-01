using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LightsOut.Api.Common;

/// <summary>
/// For an enum in a request. It reads only the texts in <see cref="JsonStringEnumMemberNameAttribute"/>.
/// The converter of .NET also accepts numbers, several names with commas between them and other upper and
/// lower case.
/// </summary>
public sealed class ExactEnumConverter<TEnum> : JsonConverter<TEnum>
    where TEnum : struct, Enum
{
    private static readonly Dictionary<string, TEnum> Values = typeof(TEnum)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .ToDictionary(
            field => field.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()!.Name,
            field => (TEnum)field.GetValue(null)!);

    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String && Values.TryGetValue(reader.GetString()!, out var value)
            ? value
            : throw new JsonException();

    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Values.Single(one => EqualityComparer<TEnum>.Default.Equals(one.Value, value)).Key);
}
