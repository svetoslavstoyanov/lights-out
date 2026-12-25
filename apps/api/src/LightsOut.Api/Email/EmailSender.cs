using System.Text;
using System.Text.RegularExpressions;
using LightsOut.Api.Accounts;
using LightsOut.Api.Settings;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using MimeKit.Utils;

namespace LightsOut.Api.Email;

/// <summary>Writes an email and hands it to the mail server. Only an <see cref="EmailJob"/> uses it.</summary>
public sealed partial class EmailSender(IOptions<ApiSettings> settings, EmailTexts texts, TimeProvider time)
{
    // For everything together: connecting, logging in and sending.
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Returns when the mail server has accepted the email. Any failure is an exception, whose message
    /// may repeat the address.
    /// </summary>
    /// <param name="values">What <see cref="EmailKind.Values"/> names.</param>
    public async Task SendAsync(
        EmailJob job, EmailKind kind, Account to, IReadOnlyDictionary<string, string> values, CancellationToken cancel)
    {
        job.Kind = kind;
        using var message = Write(kind, to, values);
        // The real time, because it is about the network. A test that moves the clock must not end it.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Limit);

        using var client = new SmtpClient();
        var server = new Uri(settings.Value.SmtpUrl);
        await client.ConnectAsync(
            server.IdnHost,
            // With 0, MailKit takes the usual port.
            Math.Max(server.Port, 0),
            server.Scheme == "smtps" ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTlsWhenAvailable,
            limit.Token);
        if (server.UserInfo.Length > 0)
        {
            var login = server.UserInfo.Split(':', 2);
            await client.AuthenticateAsync(
                Uri.UnescapeDataString(login[0]), Uri.UnescapeDataString(login.ElementAtOrDefault(1) ?? ""), limit.Token);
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

    private MimeMessage Write(EmailKind kind, Account to, IReadOnlyDictionary<string, string> values)
    {
        var (subject, text) = texts.Write(kind, to.Language, values);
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
        message.To.Add(new MailboxAddress(null, to.Email!));
        return message;
    }

    /// <summary>A line break could otherwise start another header.</summary>
    private static string OneLine(string value) => ControlCharacters().Replace(value, " ");

    [GeneratedRegex(@"\p{Cc}+")]
    private static partial Regex ControlCharacters();
}
