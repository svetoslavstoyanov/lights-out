using LightsOut.Api.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Tests.Settings;

public class ApiSettingsTests
{
    private const string Hidden = "hidden7f3a";

    private static Dictionary<string, string?> Valid() => new()
    {
        ["PRODUCT_NAME"] = "Test Product",
        ["PRODUCT_DOMAIN"] = "localhost",
        ["SUPPORT_EMAIL"] = "support@example.com",
        ["APP_VERSION"] = "1.2.3",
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
    }

    [Fact]
    public async Task EveryMissingSettingIsNamedAtStartup()
    {
        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => StartAsync([]));

        Assert.All(
            ["PRODUCT_NAME", "PRODUCT_DOMAIN", "SUPPORT_EMAIL", "APP_VERSION", "ConnectionStrings__Database"],
            name => Assert.Contains(name, error.Message, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("SUPPORT_EMAIL", Hidden)]
    [InlineData("ConnectionStrings:Database", $"Host=127.0.0.1;Port={Hidden}")]
    [InlineData("ConnectionStrings:Database", $"{Hidden}=1")]
    [InlineData("ConnectionStrings:Database", Hidden)]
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
