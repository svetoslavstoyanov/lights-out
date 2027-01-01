using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace LightsOut.Api.Tests.Common.Email;

/// <summary>A mail server that keeps what it gets and answers as a test wants.</summary>
internal sealed class TestMailServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stopped = new();
    private readonly X509Certificate2? _certificate;
    private readonly Task _accepting;

    /// <param name="certificate">With one, it speaks only TLS.</param>
    public TestMailServer(X509Certificate2? certificate = null)
    {
        _certificate = certificate;
        _listener.Start();
        _accepting = AcceptAsync();
    }

    /// <summary>
    /// The answer to an email for this address, once the server has seen all of it. Null means none at all.
    /// </summary>
    public Func<string, string?> Answer { get; set; } = _ => "250 OK";

    /// <summary>The address of each try, in their order.</summary>
    public ConcurrentQueue<string> Tries { get; } = new();

    /// <summary>The accepted emails as they came over the wire, in their order.</summary>
    public ConcurrentQueue<(string To, string Raw)> Accepted { get; } = new();

    /// <summary>The decoded user names and passwords.</summary>
    public ConcurrentQueue<string> Logins { get; } = new();

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public async ValueTask DisposeAsync()
    {
        await _stopped.CancelAsync();
        // Before the listener is closed, because the loop may be about to wait for the next caller.
        await _accepting;
        _listener.Dispose();
        _stopped.Dispose();
    }

    private async Task AcceptAsync()
    {
        var open = new List<Task>();
        try
        {
            while (true)
            {
                open.Add(ServeAsync(await _listener.AcceptTcpClientAsync(_stopped.Token)));
            }
        }
        catch (OperationCanceledException)
        {
        }

        await Task.WhenAll(open);
    }

    private async Task ServeAsync(TcpClient caller)
    {
        using var client = caller;
        try
        {
            Stream stream = client.GetStream();
            if (_certificate is not null)
            {
                var secure = new SslStream(stream);
                await secure.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = _certificate }, _stopped.Token);
                stream = secure;
            }

            using var reader = new StreamReader(stream, Encoding.UTF8);
            await using var writer = new StreamWriter(stream) { AutoFlush = true, NewLine = "\r\n" };
            await TalkAsync(reader, writer);
        }
        catch (Exception reason) when (reason is OperationCanceledException or IOException or System.Security.Authentication.AuthenticationException)
        {
        }
    }

    private async Task TalkAsync(StreamReader reader, StreamWriter writer)
    {
        await writer.WriteLineAsync("220 test");
        var to = "";
        while (await reader.ReadLineAsync(_stopped.Token) is { } line)
        {
            switch (line.Split(' ', ':')[0].ToUpperInvariant())
            {
                case "EHLO":
                    await writer.WriteLineAsync("250-test\r\n250-8BITMIME\r\n250 AUTH PLAIN");
                    break;
                case "AUTH":
                    Logins.Enqueue(Encoding.UTF8.GetString(Convert.FromBase64String(line.Split(' ')[2])));
                    await writer.WriteLineAsync("235 OK");
                    break;
                case "RCPT":
                    to = line.Split('<', '>')[1];
                    await writer.WriteLineAsync("250 OK");
                    break;
                case "DATA":
                    await writer.WriteLineAsync("354 Go on");
                    var raw = await ReadEmailAsync(reader);
                    Tries.Enqueue(to);
                    if (Answer(to) is not { } answer)
                    {
                        await Task.Delay(Timeout.Infinite, _stopped.Token);
                        return;
                    }

                    if (answer.StartsWith('2'))
                    {
                        Accepted.Enqueue((to, raw));
                    }

                    await writer.WriteLineAsync(answer);
                    break;
                case "QUIT":
                    await writer.WriteLineAsync("221 Bye");
                    return;
                default:
                    await writer.WriteLineAsync("250 OK");
                    break;
            }
        }
    }

    private async Task<string> ReadEmailAsync(StreamReader reader)
    {
        var raw = new StringBuilder();
        while (await reader.ReadLineAsync(_stopped.Token) is { } line and not ".")
        {
            raw.Append(line).Append("\r\n");
        }

        return raw.ToString();
    }
}
