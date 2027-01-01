using LightsOut.Api.Common.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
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
    private static async Task<WebApplication> StartAsync(Dictionary<string, string?> settings)
    {
        var builder = WebApplication.CreateEmptyBuilder(new());
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddApiSettings(isDocumentBuild: false);
        var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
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
    [InlineData("SMTP_URL", $"https://{Hidden}:25")]
    [InlineData("WEB_URL", $"https://example.com/{Hidden}")]
    [InlineData("LIMIT_LOGINS", Hidden)]
    [InlineData("LIMIT_LOGINS", "0")]
    [InlineData("LIMIT_SIGN_UPS", "-1")]
    [InlineData("LIMIT_EMAIL_REQUESTS", "0")]
    [InlineData("LIMIT_RESET_EMAILS_PER_ADDRESS", "0")]
    [InlineData("LIMIT_OTHER_EMAILS_PER_ADDRESS", "0")]
    [InlineData("LIMIT_NAME_CHANGES", "0")]
    [InlineData("TRUSTED_NETWORK", Hidden)]
    [InlineData("TRUSTED_NETWORK", "")]
    public async Task AWrongSettingIsNamedWithoutItsValue(string name, string value)
    {
        var settings = Valid();
        settings[name] = value;

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => StartAsync(settings));

        Assert.Contains(name.Replace(":", "__", StringComparison.Ordinal), error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Hidden, error.ToString(), StringComparison.Ordinal);
    }
}
