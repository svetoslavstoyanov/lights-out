using System.Diagnostics;
using System.Net;
using LightsOut.Api.Accounts;
using LightsOut.Api.Email;
using LightsOut.Api.Settings;
using LightsOut.Api.Tests.Data;
using LightsOut.Api.Tests.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Tests.Email;

public sealed class EmailServiceTests : IAsyncDisposable
{
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";

    private readonly StoppedClock _clock = new();
    private readonly TestMailServer _server = new();
    private readonly TestApi _api = new();
    private readonly WebApplicationFactory<Program> _app;

    public EmailServiceTests()
    {
        _app = _api
            .WithEndpoints(
                // The first part of the address of the email that the request causes.
                endpoints => endpoints.MapPost("/emails/{name}", (string name, EmailJobs queue, EmailSender sender) =>
                {
                    queue.Add(new EmailJob(ExampleEmail.Kind, IPAddress.Loopback, (job, cancel) => SendAsync(sender, job, name, cancel)));
                    return Results.Accepted();
                }),
                _clock,
                ("SMTP_URL", $"smtp://127.0.0.1:{_server.Port}"))
            .WithExampleEmail();
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
        await _server.DisposeAsync();
    }

    private static string AddressOf(string name) => $"{name}@example.com";

    private static Task SendAsync(EmailSender sender, EmailJob job, string name, CancellationToken cancel) =>
        sender.SendAsync(
            job,
            ExampleEmail.Kind,
            TestDatabase.NewAccount("Hidden-Name", AddressOf(name)),
            new Dictionary<string, string> { ["displayName"] = "Hidden-Name", ["link"] = "http://web.test/?token=hidden-token" },
            cancel);

    private void Add(Func<EmailJob, CancellationToken, Task> run) =>
        _app.Services.GetRequiredService<EmailJobs>().Add(new EmailJob(ExampleEmail.Kind, IPAddress.Loopback, run));

    private async Task RequestAsync(params string[] names)
    {
        using var client = _app.ConnectFrom("127.0.0.1");
        client.DefaultRequestHeaders.Add("traceparent", $"00-{TraceId}-00f067aa0ba902b7-01");
        foreach (var name in names)
        {
            using var response = await client.PostAsync(new Uri($"/emails/{name}", UriKind.Relative), null, Cancel);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "It did not happen");
            await Task.Delay(20, Cancel);
        }
    }

    /// <summary>Waits until a job waits this long for its next try, and then lets that time pass.</summary>
    private async Task PassAsync(int seconds)
    {
        await UntilAsync(() => _clock.Waits.Contains(TimeSpan.FromSeconds(seconds)));
        _clock.Advance(TimeSpan.FromSeconds(seconds));
    }

    private string[] Failures() =>
        [.. _api.Logs.Lines.Where(line => line.Contains("LightsOut.Api.Email", StringComparison.Ordinal))];

    private void AssertNothingPersonalInTheLogs() =>
        Assert.All(_api.Logs.Lines, line =>
        {
            Assert.DoesNotContain("@example.com", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("hidden-", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Welcome", line, StringComparison.OrdinalIgnoreCase);
        });

    [Fact]
    public async Task EmailsArriveInTheOrderOfTheirRequests()
    {
        await RequestAsync("a", "b", "c", "d");

        await UntilAsync(() => _server.Accepted.Count == 4);
        Assert.Equal(["a", "b", "c", "d"], _server.Accepted.Select(email => email.To.Split('@')[0]));
        Assert.Empty(Failures());
        AssertNothingPersonalInTheLogs();
    }

    [Fact]
    public async Task AFailedEmailWaitsForItsNextTryWithoutHoldingUpTheOthers()
    {
        _server.Answer = to => to == AddressOf("late") && _server.Tries.Count(one => one == to) < 3 ? "451 Later" : "250 OK";

        await RequestAsync("late", "next");
        await UntilAsync(() => _server.Accepted.Count == 1);
        await PassAsync(10);
        await PassAsync(20);

        await UntilAsync(() => _server.Accepted.Count == 2);
        Assert.Equal([AddressOf("next"), AddressOf("late")], _server.Accepted.Select(email => email.To));
        Assert.Empty(Failures());
    }

    [Fact]
    public async Task AfterThreeTriesOneLineTellsTheKindAndTheRequest()
    {
        _server.Answer = to => $"451 <{to}> is busy";

        await RequestAsync("never");
        await PassAsync(10);
        await PassAsync(20);

        await UntilAsync(() => Failures().Length > 0);
        var line = Assert.Single(Failures());
        Assert.Contains("[kind, example]", line, StringComparison.Ordinal);
        Assert.Contains($"[traceId, {TraceId}]", line, StringComparison.Ordinal);
        Assert.Contains("[smtpStatus, 451]", line, StringComparison.Ordinal);
        Assert.DoesNotContain("is busy", line, StringComparison.Ordinal);
        Assert.Equal(3, _server.Tries.Count);
        AssertNothingPersonalInTheLogs();
    }

    [Fact]
    public async Task ARefusalForGoodIsNotTriedAgain()
    {
        _server.Answer = to => to == AddressOf("wrong") ? "550 Unknown" : "250 OK";

        await RequestAsync("wrong", "next");

        await UntilAsync(() => _server.Accepted.Count == 1);
        Assert.Contains("[smtpStatus, 550]", Assert.Single(Failures()), StringComparison.Ordinal);
        Assert.Equal([AddressOf("wrong"), AddressOf("next")], _server.Tries);
        Assert.DoesNotContain(TimeSpan.FromSeconds(10), _clock.Waits);
    }

    // It takes the real 10 seconds of the limit.
    [Fact]
    public async Task ASilentMailServerHoldsUpTheOthersForAShortTime()
    {
        _server.Answer = to => to == AddressOf("silent") ? null : "250 OK";
        var watch = Stopwatch.StartNew();

        await RequestAsync("silent", "next");

        await UntilAsync(() => _server.Accepted.Count == 1);
        Assert.InRange(watch.Elapsed, TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(15));
        // The service starts to wait only after the next email, which may still be a moment from now.
        await UntilAsync(() => _clock.Waits.Contains(TimeSpan.FromSeconds(10)));
        Assert.Empty(Failures());
    }

    // The steps of a link: save it, send the email, then replace the older ones, or delete it again.
    [Fact]
    public async Task AJobRunsAgainFromItsBeginningAndCanUndoItsChanges()
    {
        _server.Answer = _ => _server.Tries.Count == 1 ? "451 Later" : "250 OK";
        var steps = new List<string>();
        var sender = _app.Services.GetRequiredService<EmailSender>();

        Add(async (job, cancel) =>
        {
            steps.Add("save");
            try
            {
                await SendAsync(sender, job, "link", cancel);
            }
            catch
            {
                steps.Add("delete");
                throw;
            }

            steps.Add("replace older");
        });
        await PassAsync(10);
        await RequestAsync("next");

        await UntilAsync(() => _server.Accepted.Count == 2);
        Assert.Equal(["save", "delete", "save", "replace older"], steps);
    }

    [Fact]
    public async Task AFailureAfterTheEmailWasSentDoesNotSendItTwice()
    {
        var sender = _app.Services.GetRequiredService<EmailSender>();

        Add(async (job, cancel) =>
        {
            await SendAsync(sender, job, "once", cancel);
            throw new InvalidOperationException("hidden-message");
        });
        await RequestAsync("next");

        await UntilAsync(() => _server.Accepted.Count == 2);
        Assert.Equal([AddressOf("once"), AddressOf("next")], _server.Tries);
        Assert.Contains("was sent, but", Assert.Single(Failures()), StringComparison.Ordinal);
        AssertNothingPersonalInTheLogs();
    }

    [Fact]
    public async Task ANormalStopSendsWhatWaitsAlsoForItsNextTry()
    {
        _server.Answer = to => to == AddressOf("late") && _server.Tries.Count(one => one == to) == 1 ? "451 Later" : "250 OK";
        await RequestAsync("late");
        await UntilAsync(() => _clock.Waits.Contains(TimeSpan.FromSeconds(10)));
        await RequestAsync("a", "b", "c");

        await _app.DisposeAsync();

        Assert.Equal(
            ["a", "b", "c", "late"],
            _server.Accepted.Select(email => email.To.Split('@')[0]).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ASilentMailServerDoesNotHoldUpAStopForLongerThanItsTime()
    {
        _server.Answer = _ => null;
        await using var app = _app.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(1))));
        var queue = app.Services.GetRequiredService<EmailJobs>();
        var sender = app.Services.GetRequiredService<EmailSender>();
        foreach (var name in new[] { "a", "b", "c" })
        {
            queue.Add(new EmailJob(ExampleEmail.Kind, IPAddress.Loopback, (job, cancel) => SendAsync(sender, job, name, cancel)));
        }

        await UntilAsync(() => _server.Tries.Count == 1);
        var watch = Stopwatch.StartNew();

        await app.DisposeAsync();

        Assert.InRange(watch.Elapsed, TimeSpan.FromSeconds(0.9), TimeSpan.FromSeconds(5));
        // Each lost email has its line.
        Assert.Equal(3, Failures().Length);
        Assert.Single(_server.Tries);
    }

    // The host stops its services in the opposite order, so no request can add a job to a closed queue.
    [Fact]
    public void TheWebServerStopsBeforeTheQueue()
    {
        var services = _app.Services.GetServices<IHostedService>().ToList();

        Assert.Equal("GenericWebHostService", services[^1].GetType().Name);
        Assert.Contains(services, service => service is EmailService);
        Assert.False(_app.Services.GetRequiredService<IOptions<HostOptions>>().Value.ServicesStopConcurrently);
    }

    [Fact]
    public async Task AFullQueueLosesAJobWithoutHoldingUpItsRequest()
    {
        var go = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        Add((_, _) =>
        {
            started.SetResult();
            return go.Task;
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(20), Cancel);
        for (var job = 0; job < EmailJobs.Size; job++)
        {
            Add((_, _) => Task.CompletedTask);
        }

        await RequestAsync("lost");
        go.SetResult();

        var line = Assert.Single(Failures());
        Assert.Contains("[kind, example]", line, StringComparison.Ordinal);
        Assert.Contains(TraceId, line, StringComparison.Ordinal);
        Assert.DoesNotContain("lost@", line, StringComparison.Ordinal);
    }
}

internal static class ExampleEmailHost
{
    public static WebApplicationFactory<Program> WithExampleEmail(this WebApplicationFactory<Program> app) =>
        app.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton(provider => ExampleEmail.AddTo(
                EmailTexts.ReadFiles(), provider.GetRequiredService<IOptions<ApiSettings>>().Value))));
}
