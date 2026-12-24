using System.Reflection;
using Npgsql;

namespace LightsOut.Api.Settings;

public static class ApiSettingsExtensions
{
    /// <summary>
    /// Whether the build started the app only to write its OpenAPI file. No settings and no
    /// database exist then.
    /// </summary>
    public static bool IsDocumentBuild { get; } =
        Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

    /// <summary>
    /// Adds <see cref="ApiSettings"/>. A missing or wrong setting stops the app at startup. The
    /// message has the setting's name, never its value.
    /// </summary>
    public static IServiceCollection AddApiSettings(this IServiceCollection services, bool isDocumentBuild)
    {
        var settings = services.AddOptions<ApiSettings>().BindConfiguration("");
        if (!isDocumentBuild)
        {
            settings
                .ValidateDataAnnotations()
                .Validate(
                    one => IsConnectionString(one.DatabaseConnection),
                    "ConnectionStrings__Database must be a connection string for PostgreSQL.")
                .ValidateOnStart();
        }

        return services;
    }

    private static bool IsConnectionString(string value)
    {
        try
        {
            _ = new NpgsqlConnectionStringBuilder(value);
            return true;
        }
        catch (ArgumentException)
        {
            // Its message may repeat a part of the value.
            return false;
        }
    }
}
