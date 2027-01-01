using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>One log line with the parts that the JSON logs show.</summary>
public sealed record LogLine(
    string Category, LogLevel Level, string? Event, string Text, IReadOnlyDictionary<string, object?> Fields)
{
    /// <summary>"POST /api/v1/sessions 204". An address that is not known has "-".</summary>
    public string Request => $"{Fields["method"]} {Fields["route"] ?? "-"} {Fields["status"]}";
}

/// <summary>Every log line of one host.</summary>
public sealed class LogLines : ILoggerProvider
{
    /// <summary>The texts, with that of an exception.</summary>
    public IEnumerable<string> Lines => Entries.Select(line => line.Text);

    public ConcurrentQueue<LogLine> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, Entries);

    public void Dispose()
    {
    }

    /// <summary>
    /// The line of the request with this trace ID. It is written after the answer, so this waits for it,
    /// at most 30 seconds of real time.
    /// </summary>
    public async Task<LogLine> RequestAsync(string traceId)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var found = Entries.Where(line => line.Fields.ContainsKey("route") && TraceIdOf(line) == traceId).ToArray();
            if (found.Length > 0)
            {
                return Assert.Single(found);
            }

            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), $"the request {traceId} has no line in the log");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>The errors and warnings about the request with this trace ID.</summary>
    public IReadOnlyList<LogLine> ProblemsOf(string traceId) =>
        [.. Entries.Where(line => line.Level >= LogLevel.Warning && TraceIdOf(line) == traceId)];

    private static string? TraceIdOf(LogLine line) => line.Fields.GetValueOrDefault("traceId") as string;

    private sealed class Logger(string category, ConcurrentQueue<LogLine> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var fields = new Dictionary<string, object?>();
            foreach (var (name, value) in state as IEnumerable<KeyValuePair<string, object?>> ?? [])
            {
                fields[name] = value;
            }

            lines.Enqueue(new(category, logLevel, eventId.Name, $"{formatter(state, exception)} {exception}", fields));
        }
    }
}
