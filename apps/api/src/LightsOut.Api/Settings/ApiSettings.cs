using System.ComponentModel.DataAnnotations;

namespace LightsOut.Api.Settings;

/// <summary>Every setting the API needs. The names are those of the environment variables.</summary>
public sealed class ApiSettings
{
    [ConfigurationKeyName("PRODUCT_NAME"), Display(Name = "PRODUCT_NAME"), Required]
    public string ProductName { get; init; } = "";

    [ConfigurationKeyName("PRODUCT_DOMAIN"), Display(Name = "PRODUCT_DOMAIN"), Required]
    public string ProductDomain { get; init; } = "";

    [ConfigurationKeyName("SUPPORT_EMAIL"), Display(Name = "SUPPORT_EMAIL"), Required, EmailAddress]
    public string SupportEmail { get; init; } = "";

    [ConfigurationKeyName("APP_VERSION"), Display(Name = "APP_VERSION"), Required]
    public string AppVersion { get; init; } = "";

    [ConfigurationKeyName("ConnectionStrings:Database"), Display(Name = "ConnectionStrings__Database"), Required]
    public string DatabaseConnection { get; init; } = "";
}
