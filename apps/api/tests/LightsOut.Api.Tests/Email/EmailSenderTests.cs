using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using LightsOut.Api.Accounts;
using LightsOut.Api.Email;
using LightsOut.Api.Settings;
using LightsOut.Api.Tests.Data;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace LightsOut.Api.Tests.Email;

public sealed class EmailSenderTests : IAsyncDisposable
{
    private readonly TestMailServer _server = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    private static async Task<EmailJob> SendAsync(string url, Account? account = null, string displayName = "Ann", string productName = "Test Prodüct")
    {
        var settings = new ApiSettings
        {
            ProductName = productName,
            ProductDomain = "test.example",
            SupportEmail = "support@test.example",
            SmtpUrl = url,
        };
        var sender = new EmailSender(Options.Create(settings), ExampleEmail.AddTo(EmailTexts.ReadFiles(), settings), new StoppedClock());
        var job = new EmailJob(ExampleEmail.Kind, IPAddress.Loopback, (_, _) => Task.CompletedTask);
        await sender.SendAsync(
            job,
            ExampleEmail.Kind,
            account ?? TestDatabase.NewAccount(),
            new Dictionary<string, string> { ["displayName"] = displayName, ["link"] = "http://web.test/a" },
            Cancel);
        return job;
    }

    private MimeMessage Received() =>
        MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(Assert.Single(_server.Accepted).Raw)), Cancel);

    [Fact]
    public async Task AnEmailIsPlainTextInTheLanguageOfTheAccount()
    {
        var account = TestDatabase.NewAccount();
        account.Language = "en-XA";

        var job = await SendAsync($"smtp://127.0.0.1:{_server.Port}", account);

        Assert.True(job.IsSent);
        var email = Received();
        Assert.Equal(("Test Prodüct", "support@test.example"), (email.From.Mailboxes.Single().Name, email.From.Mailboxes.Single().Address));
        Assert.Equal(account.Email, email.To.Mailboxes.Single().Address);
        Assert.Equal("en-XA: Welcome, Ann", email.Subject);
        var body = Assert.IsType<TextPart>(email.Body);
        Assert.Equal(("plain", "utf-8"), (body.ContentType.MediaSubtype, body.ContentType.Charset));
        Assert.StartsWith("Grüße, Ann\nhttp://web.test/a\n\nTest Prodüct\ntest.example\n", body.Text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        // MimeKit would otherwise take the name of the computer.
        Assert.EndsWith("@test.example", email.MessageId, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValuesWithLineBreaksAddNoHeaders()
    {
        const string Attack = "Ann\r\nBcc: other@example.com\nX-Added: 1";

        await SendAsync($"smtp://127.0.0.1:{_server.Port}", displayName: Attack, productName: Attack);

        var email = Received();
        Assert.Empty(email.Bcc);
        Assert.False(email.Headers.Contains("X-Added"));
        Assert.Equal("en: Welcome, Ann Bcc: other@example.com X-Added: 1", email.Subject);
        Assert.Single(_server.Tries);
    }

    [Theory]
    [InlineData("smtps://a%40b:p%3Aw%2F%25@mail.example", "a@b", "p:w/%")]
    [InlineData("smtp://only-a-name@mail.example:587", "only-a-name", "")]
    public void TheUserNameAndPasswordAreDecoded(string url, string name, string password)
    {
        var login = EmailSender.LoginOf(new Uri(url));

        Assert.Equal((name, password), (login?.UserName, login?.Password));
    }

    // The local mail server has no encryption either, but it asks for no password.
    [Fact]
    public async Task APasswordIsNeverSentToAServerWithoutEncryption()
    {
        await Assert.ThrowsAsync<NotSupportedException>(() => SendAsync($"smtp://name:password@127.0.0.1:{_server.Port}"));

        Assert.Empty(_server.Logins);
        Assert.Empty(_server.Tries);
    }

    [Fact]
    public async Task ACertificateThatNobodyTrustsIsRefused()
    {
        using var key = RSA.Create(2048);
        using var certificate = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        await using var secure = new TestMailServer(certificate);

        var problem = await Assert.ThrowsAsync<SslHandshakeException>(() => SendAsync($"smtps://localhost:{secure.Port}"));

        Assert.IsType<System.Security.Authentication.AuthenticationException>(problem.InnerException, exactMatch: false);
        Assert.Empty(secure.Tries);
    }

    [Fact]
    public async Task ARefusalOfTheServerIsAnError()
    {
        _server.Answer = _ => "550 No";

        var problem = await Assert.ThrowsAsync<SmtpCommandException>(() => SendAsync($"smtp://127.0.0.1:{_server.Port}"));

        Assert.Equal(550, (int)problem.StatusCode);
    }
}
