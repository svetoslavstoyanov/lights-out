using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>
/// The mail server of one host. It passes everything on to Mailpit until a test breaks it, so that
/// one test can stop emails without stopping those of others.
/// </summary>
public sealed class MailServer : IAsyncDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stopped = new();
    private readonly Task accepting;
    private int connections;

    internal MailServer(string mailpitHost, int mailpitPort)
    {
        listener.Start();
        accepting = AcceptAsync(mailpitHost, mailpitPort);
    }

    public enum State
    {
        Working,

        /// <summary>Closes each connection at once.</summary>
        Refusing,

        /// <summary>Accepts each connection and says nothing.</summary>
        Silent,
    }

    /// <summary>Applies to the connections that are made from now on.</summary>
    public State Behaviour { get; set; }

    /// <summary>How often the API has connected, also while broken.</summary>
    public int Connections => Volatile.Read(ref connections);

    /// <summary>
    /// Waits until the API has connected this often, at most 30 seconds. Each of these connections
    /// keeps the behaviour that it met, also if <see cref="Behaviour"/> changes now.
    /// </summary>
    public async Task WaitForConnectionAsync(int count)
    {
        var waited = Stopwatch.StartNew();
        while (Connections < count)
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), $"{Connections} of {count} connections were made");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    internal string Url => $"smtp://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";

    public async ValueTask DisposeAsync()
    {
        if (stopped.IsCancellationRequested)
        {
            return;
        }

        await stopped.CancelAsync();
        // Before the listener is closed, because the loop may be about to wait for the next caller.
        await accepting;
        listener.Dispose();
        stopped.Dispose();
    }

    private async Task AcceptAsync(string host, int port)
    {
        var open = new List<Task>();
        try
        {
            while (true)
            {
                var caller = await listener.AcceptTcpClientAsync(stopped.Token);
                // Read before the count, which WaitForConnectionAsync watches.
                var state = Behaviour;
                Interlocked.Increment(ref connections);
                open.Add(ServeAsync(caller, state, host, port, stopped.Token));
            }
        }
        catch (OperationCanceledException)
        {
        }

        await Task.WhenAll(open);
    }

    private static async Task ServeAsync(TcpClient caller, State state, string host, int port, CancellationToken stop)
    {
        using var client = caller;
        try
        {
            if (state == State.Silent)
            {
                await Task.Delay(Timeout.Infinite, stop);
            }
            else if (state == State.Working)
            {
                using var mailpit = new TcpClient();
                await mailpit.ConnectAsync(host, port, stop);
                await using var from = client.GetStream();
                await using var to = mailpit.GetStream();
                // Either side may close first.
                await Task.WhenAny(from.CopyToAsync(to, stop), to.CopyToAsync(from, stop));
            }
        }
        catch (Exception reason) when (reason is OperationCanceledException or IOException or SocketException)
        {
        }
    }
}
