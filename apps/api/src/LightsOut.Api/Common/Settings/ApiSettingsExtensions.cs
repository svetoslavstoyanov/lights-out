using System.Globalization;
using System.Net;
using System.Reflection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace LightsOut.Api.Common.Settings;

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
        var settings = services.AddOptions<ApiSettings>()
            .Configure<IConfiguration>((_, configuration) => CheckNumbers(configuration))
            .BindConfiguration("");
        if (!isDocumentBuild)
        {
            settings
                .ValidateDataAnnotations()
                .Validate(
                    one => IsConnectionString(one.DatabaseConnection),
                    "ConnectionStrings__Database must be a connection string for PostgreSQL.")
                .Validate(
                    one => Uri.TryCreate(one.SmtpUrl, UriKind.Absolute, out var url) && url.Scheme is "smtp" or "smtps",
                    "SMTP_URL must be an address that starts with smtp:// or smtps://.")
                .Validate(
                    one => Uri.TryCreate(one.WebUrl, UriKind.Absolute, out var url)
                        && url.Scheme is "http" or "https"
                        && url.GetLeftPart(UriPartial.Authority) == one.WebUrl,
                    "WEB_URL must be a web address without a path.")
                .Validate(
                    one => one.TrustedNetwork is null || IPNetwork.TryParse(one.TrustedNetwork, out _),
                    "TRUSTED_NETWORK must be a network, such as 172.16.0.0/12.")
                .ValidateOnStart();
        }

        return services;
    }

    /// <summary>Refuses text where a number belongs. .NET's own message would repeat the value.</summary>
    private static void CheckNumbers(IConfiguration configuration)
    {
        var problems = typeof(ApiSettings).GetProperties()
            .Where(property => property.PropertyType == typeof(int))
            .Select(property => property.GetCustomAttribute<ConfigurationKeyNameAttribute>()!.Name)
            .Where(name => configuration[name] is { } value
                && !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            .Select(name => $"{name} must be a whole number of at least 1.")
            .ToArray();
        if (problems.Length > 0)
        {
            throw new OptionsValidationException("", typeof(ApiSettings), problems);
        }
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
