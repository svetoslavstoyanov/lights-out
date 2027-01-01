using LightsOut.Api.Common.Cleanup;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LightsOut.Api.Tests;

/// <summary>
/// The real API with settings for tests. By default, no database answers at its connection, and the
/// cleanup does not run: it would log its failures and delete what a test saved with another time.
/// </summary>
public sealed class TestApi(int databasePort = 1, bool cleansUp = false) : WebApplicationFactory<Program>
{
    // The same as in compose.yaml.
    public const string DatabaseImage =
        "postgres:18.7@sha256:5bf055c7e002b432aea71501b03b09c53097f68e4456a87529efb48637fae579";

    public const string DatabaseUser = "hidden-user-7f3a";
    public const string DatabasePassword = "hidden-password-5e1c";

    public RecordedLogs Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("PRODUCT_NAME", "Test Product");
        builder.UseSetting("PRODUCT_DOMAIN", "localhost");
        builder.UseSetting("SUPPORT_EMAIL", "support@example.com");
        builder.UseSetting("APP_VERSION", "1.2.3");
        builder.UseSetting(
            "ConnectionStrings:Database",
            $"Host=127.0.0.1;Port={databasePort};Database=test;Username={DatabaseUser};Password={DatabasePassword}");
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        // Finds the request models of this project. .NET allows only one such call in a project.
        builder.ConfigureServices(services => services.AddValidation());
        if (!cleansUp)
        {
            builder.ConfigureTestServices(services =>
                services.Remove(services.Single(service => service.ImplementationType == typeof(CleanupService))));
        }
    }
}
