using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LightsOut.Api.Tests;

/// <summary>The real API with settings for tests. No database answers at its connection.</summary>
public sealed class TestApi : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("PRODUCT_NAME", "Test Product");
        builder.UseSetting("PRODUCT_DOMAIN", "localhost");
        builder.UseSetting("SUPPORT_EMAIL", "support@example.com");
        builder.UseSetting("APP_VERSION", "1.2.3");
        builder.UseSetting("ConnectionStrings:Database", "Host=127.0.0.1;Port=1;Database=test;Username=test");
    }
}
