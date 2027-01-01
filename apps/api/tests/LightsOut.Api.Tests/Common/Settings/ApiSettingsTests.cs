using LightsOut.Api.Common.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Tests.Common.Settings;

public class ApiSettingsTests
{
    private const string Hidden = "hidden7f3a";

    private static Dictionary<string, string?> Valid() => new()
    {
        ["PRODUCT_NAME"] = "Test Product",
        ["PRODUCT_DOMAIN"] = "localhost",
        ["SUPPORT_EMAIL"] = "support@example.com",
        ["APP_VERSION"] = "1.2.3",
        ["SMTP_URL"] = "smtp://127.0.0.1:1025",
        ["WEB_URL"] = "https://example.com",
        ["ConnectionStrings:Database"] = "Host=127.0.0.1;Port=5432;Database=test;Username=test;Password=test",
    };

    /// <summary>An app that has only these settings, like the real one without its environment.</summary>
    private static async Task<WebApplication> StartAsync(
        Dictionary<string, string?> settings,
        bool isDocumentBuild = false)
    {
        var builder = WebApplication.CreateEmptyBuilder(new());
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddApiSettings(isDocumentBuild);
        var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    [Fact]
    public async Task ValidSettingsAreBound()
    {
        await using var app = await StartAsync(Valid());

        var settings = app.Services.GetRequiredService<IOptions<ApiSettings>>().Value;

        Assert.Equal("Test Product", settings.ProductName);
        Assert.Equal("localhost", settings.ProductDomain);
        Assert.Equal("support@example.com", settings.SupportEmail);
        Assert.Equal("1.2.3", settings.AppVersion);
        Assert.StartsWith("Host=127.0.0.1", settings.DatabaseConnection, StringComparison.Ordinal);
        Assert.Equal("smtp://127.0.0.1:1025", settings.SmtpUrl);
        Assert.Equal("https://example.com", settings.WebUrl);
    }

    [Fact]
    public async Task TheLimitsAndTheTrustedNetworkHaveDefaults()
    {
        await using var app = await StartAsync(Valid());

        var settings = app.Services.GetRequiredService<IOptions<ApiSettings>>().Value;

        Assert.Equal(30, settings.LimitLogins);
        Assert.Equal(10, settings.LimitSignUps);
        Assert.Equal(10, settings.LimitEmailRequests);
        Assert.Equal(3, settings.LimitResetEmailsPerAddress);
        Assert.Equal(3, settings.LimitOtherEmailsPerAddress);
        Assert.Equal(10, settings.LimitNameChanges);
        Assert.Null(settings.TrustedNetwork);
    }

    [Fact]
    public async Task TheLimitsAndTheTrustedNetworkCanBeSet()
    {
        var values = Valid();
        values["LIMIT_LOGINS"] = "1";
        values["LIMIT_SIGN_UPS"] = "2";
        values["LIMIT_EMAIL_REQUESTS"] = "4";
        values["LIMIT_RESET_EMAILS_PER_ADDRESS"] = "5";
        values["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "6";
        values["LIMIT_NAME_CHANGES"] = "7";
        values["TRUSTED_NETWORK"] = "172.16.0.0/12";
        await using var app = await StartAsync(values);

        var settings = app.Services.GetRequiredService<IOptions<ApiSettings>>().Value;

        Assert.Equal(1, settings.LimitLogins);
        Assert.Equal(2, settings.LimitSignUps);
        Assert.Equal(4, settings.LimitEmailRequests);
        Assert.Equal(5, settings.LimitResetEmailsPerAddress);
        Assert.Equal(6, settings.LimitOtherEmailsPerAddress);
        Assert.Equal(7, settings.LimitNameChanges);
        Assert.Equal("172.16.0.0/12", settings.TrustedNetwork);
    }

    [Fact]
    public async Task EveryMissingSettingIsNamedAtStartup()
    {
        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => StartAsync([]));

        Assert.All(
            [
                "PRODUCT_NAME", "PRODUCT_DOMAIN", "SUPPORT_EMAIL", "APP_VERSION", "ConnectionStrings__Database",
                "SMTP_URL", "WEB_URL",
            ],
            name => Assert.Contains(name, error.Message, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("SUPPORT_EMAIL", Hidden)]
    [InlineData("ConnectionStrings:Database", $"Host=127.0.0.1;Port={Hidden}")]
    [InlineData("ConnectionStrings:Database", $"{Hidden}=1")]
    [InlineData("ConnectionStrings:Database", Hidden)]
    [InlineData("SMTP_URL", Hidden)]
    [InlineData("SMTP_URL", $"https://{Hidden}:25")]
    [InlineData("WEB_URL", Hidden)]
    [InlineData("WEB_URL", $"https://{Hidden}/")]
    [InlineData("WEB_URL", $"https://example.com/{Hidden}")]
    [InlineData("WEB_URL", $"ftp://{Hidden}")]
    [InlineData("LIMIT_LOGINS", Hidden)]
    [InlineData("LIMIT_LOGINS", "0")]
    [InlineData("LIMIT_LOGINS", "")]
    [InlineData("LIMIT_SIGN_UPS", "-1")]
    [InlineData("LIMIT_EMAIL_REQUESTS", "99999999999")]
    [InlineData("LIMIT_RESET_EMAILS_PER_ADDRESS", "0")]
    [InlineData("LIMIT_OTHER_EMAILS_PER_ADDRESS", "1.5")]
    [InlineData("LIMIT_NAME_CHANGES", "0")]
    [InlineData("LIMIT_NAME_CHANGES", Hidden)]
    [InlineData("TRUSTED_NETWORK", Hidden)]
    [InlineData("TRUSTED_NETWORK", "10.0.0.0")]
    [InlineData("TRUSTED_NETWORK", "")]
    public async Task AWrongSettingIsNamedWithoutItsValue(string name, string value)
    {
        var settings = Valid();
        settings[name] = value;

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => StartAsync(settings));

        Assert.Contains(name.Replace(":", "__", StringComparison.Ordinal), error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Hidden, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoSettingIsNeededWhileTheOpenApiFileIsBuilt()
    {
        await using var app = await StartAsync([], isDocumentBuild: true);

        Assert.NotNull(app);
    }
}
