using System.ComponentModel.DataAnnotations;

namespace LightsOut.Api.Common.Settings;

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

    /// <summary>
    /// Where emails are handed over, such as smtp://127.0.0.1:1025 or smtps://name:password@mail.example.
    /// </summary>
    [ConfigurationKeyName("SMTP_URL"), Display(Name = "SMTP_URL"), Required]
    public string SmtpUrl { get; init; } = "";

    /// <summary>The address of the website that players use, without a path or a slash at its end.</summary>
    [ConfigurationKeyName("WEB_URL"), Display(Name = "WEB_URL"), Required]
    public string WebUrl { get; init; } = "";

    /// <summary>
    /// Login attempts from one connection in 15 minutes. Passwords that confirm an email address, a change
    /// of the password or a deletion count too.
    /// </summary>
    [ConfigurationKeyName("LIMIT_LOGINS"), Display(Name = "LIMIT_LOGINS"), Range(1, int.MaxValue)]
    public int LimitLogins { get; init; } = 30;

    /// <summary>Sign-ups from one connection in one hour.</summary>
    [ConfigurationKeyName("LIMIT_SIGN_UPS"), Display(Name = "LIMIT_SIGN_UPS"), Range(1, int.MaxValue)]
    public int LimitSignUps { get; init; } = 10;

    /// <summary>Requests for an email from one connection in one hour.</summary>
    [ConfigurationKeyName("LIMIT_EMAIL_REQUESTS"), Display(Name = "LIMIT_EMAIL_REQUESTS"), Range(1, int.MaxValue)]
    public int LimitEmailRequests { get; init; } = 10;

    /// <summary>Emails to one address in one hour after password reset requests.</summary>
    [ConfigurationKeyName("LIMIT_RESET_EMAILS_PER_ADDRESS"), Display(Name = "LIMIT_RESET_EMAILS_PER_ADDRESS"), Range(1, int.MaxValue)]
    public int LimitResetEmailsPerAddress { get; init; } = 3;

    /// <summary>
    /// Emails to one address in one hour after sign-ups, and the same number again after requests for a
    /// new confirmation link.
    /// </summary>
    [ConfigurationKeyName("LIMIT_OTHER_EMAILS_PER_ADDRESS"), Display(Name = "LIMIT_OTHER_EMAILS_PER_ADDRESS"), Range(1, int.MaxValue)]
    public int LimitOtherEmailsPerAddress { get; init; } = 3;

    /// <summary>Tries to change the display name of one account in one hour.</summary>
    [ConfigurationKeyName("LIMIT_NAME_CHANGES"), Display(Name = "LIMIT_NAME_CHANGES"), Range(1, int.MaxValue)]
    public int LimitNameChanges { get; init; } = 10;

    /// <summary>
    /// A network, such as 172.16.0.0/12, that may tell the API the visitor's address. This computer
    /// always may.
    /// </summary>
    [ConfigurationKeyName("TRUSTED_NETWORK")]
    public string? TrustedNetwork { get; init; }
}
