using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Requests;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace LightsOut.Api.Tests.Data;

/// <summary>A PostgreSQL with every migration, and the real API connected to it.</summary>
public sealed class TestDatabase : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(TestApi.DatabaseImage)
        .WithDatabase("test").WithUsername(TestApi.DatabaseUser).WithPassword(TestApi.DatabasePassword).Build();
    private TestApi? _api;

    public IServiceProvider Services => _api!.Services;

    /// <summary>For another API with this database, such as one with its own settings.</summary>
    public int Port => new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()).Port;

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        _api = new TestApi(Port);
        await using var database = Open();
        await database.Database.MigrateAsync();
    }

    public AppDbContext Open() => Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext();

    /// <summary>Whether a query waits for another transaction right now.</summary>
    public async Task<bool> OneWaitsAsync()
    {
        await using var data = Open();
        return await data.Database
            .SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM pg_locks WHERE NOT granted""").SingleAsync() > 0;
    }

    /// <summary>An account that is not saved yet. Without a name or address, it gets new ones.</summary>
    public static Account NewAccount(string? name = null, string? email = null)
    {
        var normalizer = new UpperInvariantLookupNormalizer();
        name ??= $"p{Guid.NewGuid():N}"[..20];
        email ??= $"{Guid.NewGuid():N}@example.com";
        return new Account
        {
            UserName = name,
            NormalizedUserName = normalizer.NormalizeName(name),
            Email = email,
            NormalizedEmail = normalizer.NormalizeEmail(email),
            PasswordHash = "not a real hash",
            Language = "en",
            SignedUpAt = DateTimeOffset.UtcNow,
            TermsAcceptedAt = DateTimeOffset.UtcNow,
            TermsVersion = LegalVersions.Terms,
            PrivacyVersion = LegalVersions.Privacy,
        };
    }

    public async ValueTask DisposeAsync()
    {
        if (_api is not null)
        {
            await _api.DisposeAsync();
        }

        await _postgres.DisposeAsync();
    }
}
