using System.Collections.Concurrent;
using System.Net;
using LightsOut.Api.Settings;
using MailKit.Net.Smtp;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MimeKit;
using Npgsql;

namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>One example of each part of the shared support.</summary>
[Trait("Needs", "Docker")]
public class SupportTests(TestServices services)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AHostAnswersWithItsOwnMigratedDatabase()
    {
        await using var host = await services.StartHostAsync();
        using var client = host.Connect();

        using var response = await client.GetAsync(new Uri("/api/v1/status", UriKind.Relative), Cancel);

        Assert.Contains("\"database\":\"ok\"", await response.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
        await using var database = await host.OpenDatabaseAsync();
        await using var count = new NpgsqlCommand("""SELECT count(*) FROM "__EFMigrationsHistory" """, database);
        Assert.True((long)(await count.ExecuteScalarAsync(Cancel))! > 0);
    }

    // HostSettings.cs sets SMTP_URL and WEB_URL as environment variables for every host.
    [Fact]
    public async Task SettingsOfOneHostWinOverEnvironmentVariables()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_SIGN_UPS"] = "2" });

        var settings = host.Services.GetRequiredService<IOptions<ApiSettings>>().Value;

        Assert.Equal("smtp://127.0.0.1:1", Environment.GetEnvironmentVariable("SMTP_URL"));
        Assert.NotEqual("smtp://127.0.0.1:1", settings.SmtpUrl);
        Assert.Equal(TestHost.WebUrl, settings.WebUrl);
        Assert.Equal(2, settings.LimitSignUps);
    }

    [Fact]
    public async Task TheClockOfAHostMovesByDaysAndSetsOffItsTimers()
    {
        await using var host = await services.StartHostAsync();
        var time = host.Services.GetRequiredService<TimeProvider>();
        var before = time.GetUtcNow();
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), time);
        var tick = timer.WaitForNextTickAsync(Cancel);

        host.Clock.Advance(TimeSpan.FromDays(7));

        Assert.True(await tick.AsTask().WaitAsync(TimeSpan.FromSeconds(5), Cancel));
        Assert.InRange(time.GetUtcNow() - before, TimeSpan.FromDays(7), TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task EachClientHasItsOwnConnectionAddressBehindTheWebServer()
    {
        var seen = new Seen();
        await using var host = await services.StartHostAsync(
            services: all => all.AddSingleton<IStartupFilter>(seen));
        using var one = host.Connect();
        using var other = host.Connect();
        using var outside = host.ConnectFrom("203.0.113.9", forwardedFor: "192.0.2.1");

        foreach (var client in new[] { one, other, outside })
        {
            using var response = await client.GetAsync(new Uri("/api/v1/status", UriKind.Relative), Cancel);
        }

        var requests = seen.Requests.ToArray();
        Assert.Equal(
            [IPAddress.Loopback, IPAddress.Loopback, IPAddress.Parse("203.0.113.9")],
            requests.Select(request => request.Remote));
        Assert.NotEqual(requests[0].ForwardedFor, requests[1].ForwardedFor);
        Assert.Equal("192.0.2.1", requests[2].ForwardedFor);
    }

    [Fact]
    public async Task EmailsOfAHostArriveWithTheirLinks()
    {
        await using var host = await services.StartHostAsync();
        var address = TestData.NewEmail();

        await SendAsync(host, address, $"Open {TestHost.WebUrl}/confirm-email?token=abc_-1\r\nor not.");

        var email = Assert.Single(await host.Mail.WaitForAsync(address));
        Assert.Equal(TestHost.SupportEmail, email.FromAddress);
        Assert.Equal("abc_-1", email.TokenFor("/confirm-email"));
    }

    [Fact]
    public async Task ABrokenMailServerOfAHostGetsNoEmail()
    {
        await using var host = await services.StartHostAsync();
        var address = TestData.NewEmail();
        host.MailServer.Behaviour = MailServer.State.Refusing;

        await Assert.ThrowsAnyAsync<Exception>(() => SendAsync(host, address, "lost"));

        Assert.Equal(1, host.MailServer.Connections);
        Assert.Empty(await host.Mail.ToAsync(address));
    }

    [Fact]
    public async Task AConfirmedPlayerIsLoggedIn()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();

        var session = await host.LogInPlayerAsync(player);

        using var response = await host.GetAccountAsync(session.Pair);
        Assert.Contains(player.DisplayName, await response.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APlayerIsLoggedInWithTwoSessions()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();

        var first = await host.LogInPlayerAsync(player);
        var second = await host.LogInPlayerAsync(player);

        Assert.NotEqual(first.Value, second.Value);
        foreach (var session in new[] { first, second })
        {
            using var response = await host.GetAccountAsync(session.Pair);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task APlayerIsLoggedInWithStayLoggedIn()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();

        var session = await host.LogInPlayerAsync(player, stayLoggedIn: true);

        using var response = await host.GetAccountAsync(session.Pair);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand("""SELECT "StayLoggedIn" FROM "Sessions" """, database);
        Assert.True((bool)(await query.ExecuteScalarAsync(Cancel))!);
    }

    /// <summary>Stands for the API, which cannot send emails yet.</summary>
    private static async Task SendAsync(TestHost host, string to, string text)
    {
        var url = new Uri(host.Services.GetRequiredService<IOptions<ApiSettings>>().Value.SmtpUrl);
        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(TestHost.ProductName, TestHost.SupportEmail));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = "Example";
        message.Body = new TextPart("plain") { Text = text };
        using var client = new SmtpClient();
        await client.ConnectAsync(url.Host, url.Port, cancellationToken: Cancel);
        await client.SendAsync(new SmtpSendRequest(message), Cancel);
        await client.DisconnectAsync(quit: true, Cancel);
    }

    /// <summary>Notes how each request reaches the API, before the API reads any of it.</summary>
    private sealed class Seen : IStartupFilter
    {
        public ConcurrentQueue<(IPAddress? Remote, string ForwardedFor)> Requests { get; } = new();

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use((context, rest) =>
                {
                    Requests.Enqueue((
                        context.Connection.RemoteIpAddress,
                        context.Request.Headers["X-Forwarded-For"].ToString()));
                    return rest(context);
                });
                next(app);
            };
    }
}
