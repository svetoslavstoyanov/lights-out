using System.Net;
using LightsOut.Api.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>The real API, as <see cref="TestServices.StartHostAsync"/> starts it.</summary>
public sealed class TestHost : WebApplicationFactory<Program>
{
    public const string ProductName = "Test Product";
    public const string ProductDomain = "test.example";
    public const string SupportEmail = "support@test.example";

    /// <summary>Email links start with this, unless the host has its own WEB_URL.</summary>
    public const string WebUrl = "http://web.test";

    // Read and removed before the API sees the request. It is not part of the product.
    private const string RemoteAddressHeader = "Test-Remote-Address";

    private readonly string database;
    private readonly Dictionary<string, string> settings;
    private readonly Action<IServiceCollection>? changes;
    private int connections;

    internal TestHost(
        string database,
        MailServer mailServer,
        Mailbox mail,
        IReadOnlyDictionary<string, string>? settings,
        Action<IServiceCollection>? changes)
    {
        this.database = database;
        this.changes = changes;
        MailServer = mailServer;
        Mail = mail;
        this.settings = new Dictionary<string, string>
        {
            ["PRODUCT_NAME"] = ProductName,
            ["PRODUCT_DOMAIN"] = ProductDomain,
            ["SUPPORT_EMAIL"] = SupportEmail,
            ["APP_VERSION"] = "1.2.3",
            ["WEB_URL"] = WebUrl,
            ["SMTP_URL"] = mailServer.Url,
            ["ConnectionStrings:Database"] = database,
        };
        foreach (var (name, value) in settings ?? new Dictionary<string, string>())
        {
            this.settings[name] = value;
        }
    }

    /// <summary>The time of this host. It runs as usual and can be moved forward.</summary>
    public TestClock Clock { get; } = new();

    /// <summary>The emails that arrived, of all hosts. Use addresses from <see cref="TestData"/>.</summary>
    public Mailbox Mail { get; }

    /// <summary>The mail server of this host, which a test can break and repair.</summary>
    public MailServer MailServer { get; }

    /// <summary>
    /// A browser as the web server passes it on: from this computer, with the visitor's address in
    /// X-Forwarded-For. Each call is a new connection, unless it gets the address of another. Each
    /// client has its own cookies and does not follow redirects.
    /// </summary>
    public HttpClient Connect(string? address = null)
    {
        var client = NewClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", address ?? NewAddress());
        return client;
    }

    /// <summary>
    /// A caller that reaches the API from another computer, for example one that fakes
    /// X-Forwarded-For, or a web server in TRUSTED_NETWORK.
    /// </summary>
    public HttpClient ConnectFrom(string remoteAddress, string? forwardedFor = null)
    {
        var client = NewClient();
        client.DefaultRequestHeaders.Add(RemoteAddressHeader, remoteAddress);
        if (forwardedFor is not null)
        {
            client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
        }

        return client;
    }

    /// <summary>The database of this host, for what no endpoint shows, such as security records.</summary>
    public async Task<NpgsqlConnection> OpenDatabaseAsync()
    {
        var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    /// <summary>
    /// Stops the API as a normal stop does, which first sends the emails that wait. So after this,
    /// an email that did not arrive will not arrive.
    /// </summary>
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await MailServer.DisposeAsync();
        await using var connection = new NpgsqlConnection(database);
        NpgsqlConnection.ClearPool(connection);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Production);
        foreach (var (name, value) in settings)
        {
            builder.UseSetting(name, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IStartupFilter, RemoteAddress>();
            services.AddSingleton<IHostedService, Migration>();
            changes?.Invoke(services);
        });
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.Timeout = TimeSpan.FromSeconds(30);
    }

    private HttpClient NewClient() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            // A browser sends a Secure cookie only over HTTPS.
            BaseAddress = new Uri(settings["WEB_URL"].StartsWith("https:", StringComparison.Ordinal)
                ? "https://localhost"
                : "http://localhost"),
            AllowAutoRedirect = false,
        });

    // Addresses that no real computer has (RFC 2544).
    private string NewAddress()
    {
        var number = Interlocked.Increment(ref connections);
        return $"198.18.{number / 250}.{number % 250 + 1}";
    }

    /// <summary>
    /// The test server gives a request no remote address. This sets one before everything else: this
    /// computer, as for the web server, unless the client names another.
    /// </summary>
    private sealed class RemoteAddress : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use((context, rest) =>
                {
                    var named = context.Request.Headers[RemoteAddressHeader].ToString();
                    context.Request.Headers.Remove(RemoteAddressHeader);
                    context.Connection.RemoteIpAddress = named.Length > 0 ? IPAddress.Parse(named) : IPAddress.Loopback;
                    return rest(context);
                });
                next(app);
            };
    }

    /// <summary>Makes the database before any background service of the API starts.</summary>
    private sealed class Migration(IDbContextFactory<AppDbContext> databases) : IHostedLifecycleService
    {
        public async Task StartingAsync(CancellationToken cancellationToken)
        {
            await using var context = await databases.CreateDbContextAsync(cancellationToken);
            await context.Database.MigrateAsync(cancellationToken);
        }

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
