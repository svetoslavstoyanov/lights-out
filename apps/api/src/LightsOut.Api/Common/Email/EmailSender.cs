using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using LightsOut.Api.Common.Settings;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using MimeKit.Utils;

namespace LightsOut.Api.Common.Email;

/// <summary>Writes an email and hands it to the mail server. Only an <see cref="EmailJob"/> uses it.</summary>
public sealed partial class EmailSender(IOptions<ApiSettings> settings, EmailTexts texts, TimeProvider time)
{
    // For everything together: connecting, logging in and sending.
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Returns when the mail server has accepted the email. Any failure is an exception, whose message
    /// may repeat the address.
    /// </summary>
    /// <param name="address">Where it goes. Not a whole account, so that no job has to hold its password hash.</param>
    /// <param name="language">Chooses the texts.</param>
    /// <param name="values">What <see cref="EmailKind.Values"/> names.</param>
    public async Task SendAsync(
        EmailJob job,
        EmailKind kind,
        string address,
        string language,
        IReadOnlyDictionary<string, string> values,
        CancellationToken cancel)
    {
        job.Kind = kind;
        using var message = Write(kind, address, language, values);
        // The real time, because it is about the network. A test that moves the clock must not end it.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Limit);

        using var client = new SmtpClient();
        var server = new Uri(settings.Value.SmtpUrl);
        var login = LoginOf(server);
        await client.ConnectAsync(
            server.IdnHost,
            // With 0, MailKit takes the usual port.
            Math.Max(server.Port, 0),
            server.Scheme == "smtps" ? SecureSocketOptions.SslOnConnect
                // A password never travels without encryption. It fails if the server has none.
                : login is not null ? SecureSocketOptions.StartTls
                : SecureSocketOptions.StartTlsWhenAvailable,
            limit.Token);
        if (login is not null)
        {
            await client.AuthenticateAsync(login, limit.Token);
        }

        await client.SendAsync(new SmtpSendRequest(message), limit.Token);
        job.IsSent = true;
        try
        {
            await client.DisconnectAsync(quit: true, limit.Token);
        }
        catch (Exception)
        {
            // Only politeness. The email is already with the server.
        }
    }

    /// <summary>The user name and password in SMTP_URL, if it has them.</summary>
    public static NetworkCredential? LoginOf(Uri server)
    {
        if (server.UserInfo.Length == 0)
        {
            return null;
        }

        var parts = server.UserInfo.Split(':', 2);
        return new(Uri.UnescapeDataString(parts[0]), Uri.UnescapeDataString(parts.ElementAtOrDefault(1) ?? ""));
    }

    private MimeMessage Write(EmailKind kind, string address, string language, IReadOnlyDictionary<string, string> values)
    {
        var (subject, text) = texts.Write(kind, language, values);
        var body = new TextPart("plain");
        body.SetText(Encoding.UTF8, text);
        var message = new MimeMessage
        {
            Subject = OneLine(subject),
            Date = time.GetUtcNow(),
            // Without it, MimeKit writes the name of this computer.
            MessageId = MimeUtils.GenerateMessageId(settings.Value.ProductDomain),
            Body = body,
        };
        message.From.Add(new MailboxAddress(OneLine(settings.Value.ProductName), settings.Value.SupportEmail));
        message.To.Add(new MailboxAddress(null, address));
        return message;
    }

    /// <summary>A line break could otherwise start another header.</summary>
    private static string OneLine(string value) => ControlCharacters().Replace(value, " ");

    [GeneratedRegex(@"\p{Cc}+")]
    private static partial Regex ControlCharacters();
}
