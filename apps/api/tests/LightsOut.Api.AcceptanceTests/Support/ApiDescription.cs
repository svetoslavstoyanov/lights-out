using System.Text.Json;

namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>One endpoint as the published description names it.</summary>
/// <param name="Fields">The fields of its body with their types, such as "string". Empty without a body.</param>
public sealed record Operation(string Method, string Path, IReadOnlyDictionary<string, string> Fields)
{
    public bool HasBody => Fields.Count > 0;

    public override string ToString() => $"{Method} {Path}";
}

/// <summary>
/// The published description, apps/api/openapi/v1.json, which each build writes. A test that reads its
/// endpoints here covers a new one without a change.
/// </summary>
public static class ApiDescription
{
    /// <summary>Every endpoint, in the order of the file.</summary>
    public static IReadOnlyList<Operation> Operations { get; } = Read();

    private static List<Operation> Read()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "compose.yaml")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        using var document = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(folder.FullName, "apps", "api", "openapi", "v1.json")));
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        return [.. document.RootElement.GetProperty("paths").EnumerateObject().SelectMany(path =>
            path.Value.EnumerateObject().Select(method =>
                new Operation(method.Name.ToUpperInvariant(), path.Name, FieldsOf(method.Value, schemas))))];
    }

    private static Dictionary<string, string> FieldsOf(JsonElement operation, JsonElement schemas) =>
        operation.TryGetProperty("requestBody", out var body)
            ? Resolve(body.GetProperty("content").GetProperty("application/json").GetProperty("schema"), schemas)
                .GetProperty("properties").EnumerateObject()
                .ToDictionary(field => field.Name, field => Resolve(field.Value, schemas).GetProperty("type").GetString()!)
            : [];

    private static JsonElement Resolve(JsonElement schema, JsonElement schemas) =>
        schema.TryGetProperty("$ref", out var reference)
            ? schemas.GetProperty(reference.GetString()!.Split('/')[^1])
            : schema;
}
