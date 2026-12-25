using System.Text.RegularExpressions;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using LightsOut.Api.AcceptanceTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(TestServices))]

namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>
/// One PostgreSQL and one Mailpit for all tests of this project, started when the first host is
/// asked for. A test class takes it in its constructor. Mark such a class with
/// <c>[Trait("Needs", "Docker")]</c>.
/// </summary>
public sealed class TestServices : IAsyncDisposable
{
    private readonly Lazy<Task<PostgreSqlContainer>> postgres = new(StartPostgresAsync);
    private readonly Lazy<Task<IContainer>> mailpit = new(StartMailpitAsync);

    /// <summary>
    /// Starts the real API with a new, empty database, a clock and a mail server of its own, so
    /// hosts never see each other's accounts, limits or time. Dispose it at the end of the test.
    /// </summary>
    /// <param name="settings">Settings by the names of their environment variables, for this host.</param>
    /// <param name="services">Changes to the services of this host.</param>
    public async Task<TestHost> StartHostAsync(
        IReadOnlyDictionary<string, string>? settings = null,
        Action<IServiceCollection>? services = null)
    {
        var database = postgres.Value;
        var mail = mailpit.Value;
        await Task.WhenAll(database, mail);

        var connection = new NpgsqlConnectionStringBuilder((await database).GetConnectionString())
        {
            Database = $"test_{Guid.NewGuid():N}",
        };
        var container = await mail;
        var host = new TestHost(
            connection.ConnectionString,
            new MailServer(container.Hostname, container.GetMappedPublicPort(1025)),
            new Mailbox(new UriBuilder("http", container.Hostname, container.GetMappedPublicPort(8025)).Uri),
            settings,
            services);
        try
        {
            // Asking for a service starts the host.
            _ = host.Services;
        }
        catch
        {
            await host.DisposeAsync();
            throw;
        }

        return host;
    }

    public async ValueTask DisposeAsync()
    {
        if (postgres.IsValueCreated)
        {
            await (await postgres.Value).DisposeAsync();
        }

        if (mailpit.IsValueCreated)
        {
            await (await mailpit.Value).DisposeAsync();
        }
    }

    private static async Task<PostgreSqlContainer> StartPostgresAsync()
    {
        var container = new PostgreSqlBuilder(ImageOf("postgres"))
            // Every host has a database of its own, with its own connections.
            .WithCommand("-c", "max_connections=500")
            .Build();
        await container.StartAsync();
        return container;
    }

    private static async Task<IContainer> StartMailpitAsync()
    {
        var container = new ContainerBuilder(ImageOf("axllent/mailpit"))
            .WithPortBinding(1025, assignRandomHostPort: true)
            .WithPortBinding(8025, assignRandomHostPort: true)
            // By default it keeps only the newest 500.
            .WithEnvironment("MP_MAX_MESSAGES", "0")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted("/mailpit", "readyz"))
            .Build();
        await container.StartAsync();
        return container;
    }

    /// <summary>The same image, with the same content, as compose.yaml runs.</summary>
    private static string ImageOf(string name)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "compose.yaml")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        var compose = File.ReadAllText(Path.Combine(folder.FullName, "compose.yaml"));
        var image = Regex.Match(compose, $@"image:\s*({Regex.Escape(name)}:\S+)");
        Assert.True(image.Success, $"compose.yaml has no image {name}");
        return image.Groups[1].Value;
    }
}
