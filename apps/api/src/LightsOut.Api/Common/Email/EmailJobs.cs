using System.Threading.Channels;

namespace LightsOut.Api.Common.Email;

/// <summary>The jobs that wait for the <see cref="EmailService"/>. It is in memory, so a crash loses them.</summary>
public sealed partial class EmailJobs(ILogger<EmailJobs> logger)
{
    /// <summary>Far more than players need, and only a few megabytes.</summary>
    public const int Size = 10_000;

    private readonly Channel<EmailJob> _jobs = Channel.CreateBounded<EmailJob>(Size);

    internal ChannelReader<EmailJob> Reader => _jobs.Reader;

    /// <summary>
    /// Adds a job without waiting, so that a request takes the same time in every case. A full queue
    /// loses the job with a line in the log, and the player can ask again.
    /// </summary>
    public void Add(EmailJob job)
    {
        if (!_jobs.Writer.TryWrite(job))
        {
            LogNoSpace(job.Kind.Name, job.Request.TraceId.ToString());
        }
    }

    /// <summary>Takes no more jobs. Those inside stay.</summary>
    internal void Close() => _jobs.Writer.TryComplete();

    [LoggerMessage(LogLevel.Error, "The email {kind} was not sent, because the queue is full or closed, trace ID {traceId}")]
    private partial void LogNoSpace(string kind, string traceId);
}
