using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using LightsOut.Api.Common.Email;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Common.Email;

/// <summary>The emails of real accounts: their arrival in Mailpit, and the limits of their addresses.</summary>
[Trait("Needs", "Docker")]
public sealed class EmailDeliveryTests(TestDatabase database, EmailDeliveryTests.Mailpit mailpit)
    : IClassFixture<TestDatabase>, IClassFixture<EmailDeliveryTests.Mailpit>
{
    private readonly StoppedClock _clock = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> Start(TestApi api, string? smtpUrl = null) =>
        api.WithEndpoints(_ => { }, _clock, ("SMTP_URL", smtpUrl ?? mailpit.SmtpUrl), ("LIMIT_OTHER_EMAILS_PER_ADDRESS", "2"))
            .WithExampleEmail();

    private async Task<Account> SaveAccountAsync()
    {
        var account = TestDatabase.NewAccount();
        await using var data = database.Open();
        data.Users.Add(account);
        await data.SaveChangesAsync(Cancel);
        return account;
    }

    /// <summary>A job as the features write one: find the account, take a place, send.</summary>
    private static void Add(IServiceProvider services, string email, string visitor, Func<EmailLimits, Limit> choose, bool hasPlace = false)
    {
        var sender = services.GetRequiredService<EmailSender>();
        var limits = services.GetRequiredService<EmailLimits>();
        var databases = services.GetRequiredService<IDbContextFactory<LightsOut.Api.Data.AppDbContext>>();
        services.GetRequiredService<EmailJobs>().Add(new EmailJob(ExampleEmail.Kind, IPAddress.Parse(visitor), async (job, cancel) =>
        {
            await using var data = await databases.CreateDbContextAsync(cancel);
            var account = await data.Users.SingleOrDefaultAsync(one => one.NormalizedEmail == email, cancel);
            if (account is null || !await job.TryTakePlaceAsync(choose(limits), account.NormalizedEmail!, account.Id))
            {
                return;
            }

            await sender.SendAsync(
                job,
                ExampleEmail.Kind,
                account.Email!,
                account.Language,
                new Dictionary<string, string> { ["displayName"] = account.UserName!, ["link"] = "http://web.test/a" },
                cancel);
        })
        { HasPlace = hasPlace });
    }

    private async Task<List<SecurityRecord>> RecordsOfAsync(Account account)
    {
        await using var data = database.Open();
        return await data.SecurityRecords.Where(record => record.AccountId == account.Id).ToListAsync(Cancel);
    }

    [Fact]
    public async Task AnEmailArrivesInTheMailbox()
    {
        var account = await SaveAccountAsync();
        await using var api = new TestApi(database.Port);
        await using var app = Start(api);

        Add(app.Services, account.NormalizedEmail!, "192.0.2.1", limits => limits.NewLinks);
        await app.DisposeAsync();

        var email = Assert.Single(await mailpit.ToAsync(account.Email!));
        Assert.Equal("Test Product", email.GetProperty("From").GetProperty("Name").GetString());
        Assert.Equal("support@example.com", email.GetProperty("From").GetProperty("Address").GetString());
        Assert.Equal($"en: Welcome, {account.UserName}", email.GetProperty("Subject").GetString());
        Assert.StartsWith($"Grüße, {account.UserName}", email.GetProperty("Text").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OverTheLimitOfAnAddressNoEmailIsSentAndOneRecordIsSaved()
    {
        var account = await SaveAccountAsync();
        var address = account.NormalizedEmail!;
        await using var api = new TestApi(database.Port);
        await using var app = Start(api);

        Add(app.Services, "UNKNOWN@EXAMPLE.COM", "192.0.2.1", limits => limits.NewLinks);
        for (var visitor = 1; visitor <= 4; visitor++)
        {
            Add(app.Services, address, $"192.0.2.{visitor}", limits => limits.NewLinks);
        }

        // The other limits still have places.
        Add(app.Services, address, "192.0.2.5", limits => limits.Resets);
        Add(app.Services, address, "192.0.2.5", limits => limits.SignUps);
        // The request already took a place, so the job needs none.
        Add(app.Services, address, "192.0.2.6", limits => limits.NewLinks, hasPlace: true);
        await app.DisposeAsync();

        Assert.Equal(5, (await mailpit.ToAsync(account.Email!)).Count);
        var record = Assert.Single(await RecordsOfAsync(account));
        Assert.Equal((SecurityRecordType.LimitReached, IPAddress.Parse("192.0.2.3")), (record.Type, record.IpAddress));
    }

    [Fact]
    public async Task AnEmailTakesOnePlaceForAllItsTriesAndKeepsItWhenAllFail()
    {
        var account = await SaveAccountAsync();
        await using var server = new TestMailServer { Answer = _ => "451 Later" };
        await using var api = new TestApi(database.Port);
        await using var app = Start(api, $"smtp://127.0.0.1:{server.Port}");

        // A stop does not wait between the tries.
        Add(app.Services, account.NormalizedEmail!, "192.0.2.1", limits => limits.NewLinks);
        var limit = app.Services.GetRequiredService<EmailLimits>().NewLinks;
        await app.DisposeAsync();

        Assert.Equal(3, server.Tries.Count);
        Assert.True(limit.TryEnter(account.NormalizedEmail!, out _));
        Assert.False(limit.TryEnter(account.NormalizedEmail!, out _));
        Assert.Empty(await RecordsOfAsync(account));
    }

    /// <summary>The mail server of local work, in a container.</summary>
    public sealed class Mailpit : IAsyncLifetime
    {
        // The same as in compose.yaml.
        private const string Image =
            "axllent/mailpit:v1.35.1@sha256:1f1a10999bb1ff72519f4d2693b1e08d878dd90f3beeb6abb5ecf1889f960721";

        private readonly HttpClient _http = new();
        private readonly IContainer _container = new ContainerBuilder(Image)
            .WithPortBinding(1025, assignRandomHostPort: true)
            .WithPortBinding(8025, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted("/mailpit", "readyz"))
            .Build();

        public string SmtpUrl => $"smtp://{_container.Hostname}:{_container.GetMappedPublicPort(1025)}";

        public async ValueTask InitializeAsync() => await _container.StartAsync();

        public async Task<List<JsonElement>> ToAsync(string address)
        {
            var api = new UriBuilder("http", _container.Hostname, _container.GetMappedPublicPort(8025), "api/v1/").Uri;
            var found = await _http.GetFromJsonAsync<JsonElement>(
                new Uri(api, $"search?query={Uri.EscapeDataString($"to:\"{address}\"")}"), Cancel);
            var emails = new List<JsonElement>();
            foreach (var one in found.GetProperty("messages").EnumerateArray())
            {
                emails.Add(await _http.GetFromJsonAsync<JsonElement>(
                    new Uri(api, $"message/{one.GetProperty("ID").GetString()}"), Cancel));
            }

            return emails;
        }

        public async ValueTask DisposeAsync()
        {
            _http.Dispose();
            await _container.DisposeAsync();
        }
    }
}
