using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LightsOut.Api.Tests.Common.Logging;

/// <summary>The API as a program of its own, with a real web server, to read what it prints.</summary>
public sealed partial class ApiProcess : IAsyncDisposable
{
    private readonly Process process;
    private readonly ConcurrentQueue<string> lines = new();

    private ApiProcess()
    {
        var start = new ProcessStartInfo("dotnet", [typeof(Program).Assembly.Location])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment =
            {
                // Any free port.
                ["ASPNETCORE_URLS"] = "http://127.0.0.1:0",
                ["ASPNETCORE_ENVIRONMENT"] = "Production",
                ["PRODUCT_NAME"] = "Test Product",
                ["PRODUCT_DOMAIN"] = "localhost",
                ["SUPPORT_EMAIL"] = "support@example.com",
                ["APP_VERSION"] = "1.2.3",
                ["ConnectionStrings__Database"] = "Host=127.0.0.1;Port=1;Database=test;Username=test",
            },
        };
        process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, line) => lines.Enqueue(line.Data ?? "");
        process.ErrorDataReceived += (_, line) => lines.Enqueue(line.Data ?? "");
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    public Uri Address { get; private set; } = null!;

    /// <summary>Everything it printed so far, on both streams.</summary>
    public string[] Lines => [.. lines.Where(line => line.Length > 0)];

    /// <summary>The fields of each request's line.</summary>
    public JsonElement[] Requests =>
        [
            .. Lines
                .Select(line => JsonElement.Parse(line).GetProperty("State"))
                .Where(state => state.TryGetProperty("durationMs", out _)),
        ];

    public static async Task<ApiProcess> StartAsync()
    {
        var api = new ApiProcess();
        await api.WaitAsync(() => api.lines.Any(line => ListeningAt().IsMatch(line)));
        api.Address = new Uri(api.lines.Select(line => ListeningAt().Match(line).Value).First(url => url.Length > 0));
        return api;
    }

    public async Task WaitAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            // Starting alone can take more than 10 seconds on a busy computer.
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), $"It printed only:\n{string.Join('\n', lines)}");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        process.Kill();
        await process.WaitForExitAsync();
        process.Dispose();
    }

    [GeneratedRegex(@"http://127\.0\.0\.1:\d+")]
    private static partial Regex ListeningAt();
}
