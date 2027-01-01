using System.Diagnostics;
using LightsOut.Api.Common.Logging;
using MailKit.Net.Smtp;

namespace LightsOut.Api.Common.Email;

/// <summary>
/// Runs the jobs of the <see cref="EmailJobs"/> one at a time and in their order. A job that failed
/// waits beside the queue for its next try, so that it holds up the others only while it runs.
/// </summary>
public sealed partial class EmailService(EmailJobs queue, TimeProvider time, ILogger<EmailService> logger)
    : BackgroundService
{
    // Before the second and the third try. With three tries of at most 10 seconds, one minute in total.
    private static readonly TimeSpan[] Waits = [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)];

    // Only the loop uses it.
    private readonly PriorityQueue<EmailJob, DateTimeOffset> _retries = new();

    /// <summary>
    /// Sends what waits, also what waits for another try, until the shutdown time of .NET is over. The
    /// web server has already stopped by then, because .NET starts it last and stops it first.
    /// </summary>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        queue.Close();
        if (ExecuteTask is { } sending)
        {
            await sending.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        // Ends the job that still runs. It may undo its changes, and the loop then only logs what is left.
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await base.StopAsync(end.Token);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The app can also end without a normal stop, and then the loop must end too.
        using var _ = stoppingToken.Register(queue.Close);
        while (await NextAsync() is { } job)
        {
            await RunAsync(job, stoppingToken);
        }
    }

    /// <summary>Waits for the next job. Null means that the queue is closed and nothing is left.</summary>
    private async Task<EmailJob?> NextAsync()
    {
        while (true)
        {
            var isLast = queue.Reader.Completion.IsCompleted;
            var wait = Timeout.InfiniteTimeSpan;
            if (_retries.TryPeek(out var retry, out var due))
            {
                wait = due - time.GetUtcNow();
                // While stopping, the last jobs do not wait for their time.
                if (wait <= TimeSpan.Zero || isLast)
                {
                    return _retries.Dequeue();
                }
            }

            if (isLast)
            {
                return null;
            }

            if (queue.Reader.TryRead(out var job))
            {
                return job;
            }

            using var enough = new CancellationTokenSource();
            await Task.WhenAny(
                queue.Reader.WaitToReadAsync(enough.Token).AsTask(),
                Task.Delay(wait, time, enough.Token));
            await enough.CancelAsync();
        }
    }

    private async Task RunAsync(EmailJob job, CancellationToken stop)
    {
        // Gives every line that is logged during the job the trace ID of its request.
        using var activity = new Activity("email");
        if (job.Request != default)
        {
            activity.SetParentId(job.Request.TraceId, job.Request.SpanId, job.Request.TraceFlags);
        }

        activity.Start();
        job.Tries++;
        try
        {
            stop.ThrowIfCancellationRequested();
            await job.RunAsync(stop);
        }
        catch (Exception reason)
        {
            var status = (int?)(reason as SmtpCommandException)?.StatusCode;
            if (job.IsSent)
            {
                LogNotFinished(job.Kind.Name, activity.TraceId.ToString(), RequestLog.Describe(reason));
            }
            // From 500 on, the mail server says that another try is no use.
            else if (status >= 500 || job.Tries > Waits.Length || stop.IsCancellationRequested)
            {
                LogNotSent(job.Kind.Name, activity.TraceId.ToString(), status, RequestLog.Describe(reason));
            }
            else
            {
                _retries.Enqueue(job, time.GetUtcNow() + Waits[job.Tries - 1]);
            }
        }
    }

    // The answer of the mail server stays out, because it often repeats the address. Its number is enough.
    [LoggerMessage(LogLevel.Error, "The email {kind} was not sent, trace ID {traceId}, answer {smtpStatus}: {errors}")]
    private partial void LogNotSent(string kind, string traceId, int? smtpStatus, string errors);

    [LoggerMessage(LogLevel.Error, "The email {kind} was sent, but what follows it failed, trace ID {traceId}: {errors}")]
    private partial void LogNotFinished(string kind, string traceId, string errors);
}
