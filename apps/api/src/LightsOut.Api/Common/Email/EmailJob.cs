using System.Diagnostics;
using System.Net;
using LightsOut.Api.Common.Security;

namespace LightsOut.Api.Common.Email;

/// <summary>
/// The work behind one request: it looks up the account and sends an email, if there is one to send.
/// After a failure, <paramref name="run"/> runs again from its beginning, so it undoes its own changes
/// when <see cref="EmailSender.SendAsync"/> fails.
/// </summary>
/// <param name="kind">The email that is expected, for the logs.</param>
/// <param name="ipAddress">The visitor who caused it, for the record of a reached limit.</param>
/// <param name="run">Gets this job.</param>
public sealed class EmailJob(EmailKind kind, IPAddress ipAddress, Func<EmailJob, CancellationToken, Task> run)
{
    /// <summary>The email that is expected, and then the one that <see cref="EmailSender"/> sends.</summary>
    public EmailKind Kind { get; internal set; } = kind;

    /// <summary>Whether it has its place in the limit of the address. Set it if the request took one.</summary>
    public bool HasPlace { get; set; }

    /// <summary>Whether the mail server accepted the email. The job does not run again then.</summary>
    public bool IsSent { get; internal set; }

    /// <summary>The request that made this job.</summary>
    internal ActivityContext Request { get; } = Activity.Current?.Context ?? default;

    internal int Tries { get; set; }

    /// <summary>
    /// Takes a place in the limit of this address, once for all tries. If there is none, it adds the
    /// security record and the job must send and change nothing.
    /// </summary>
    /// <param name="limit">One of the <see cref="EmailLimits"/>.</param>
    /// <param name="address">The normalised address of the account.</param>
    /// <param name="accountId">For the security record.</param>
    public async Task<bool> TryTakePlaceAsync(Limit limit, string address, Guid accountId)
    {
        if (!HasPlace && !(HasPlace = limit.TryEnter(address, out _)))
        {
            await limit.RecordRefusalAsync(address, ipAddress, accountId);
        }

        return HasPlace;
    }

    internal Task RunAsync(CancellationToken cancel) => run(this, cancel);
}
