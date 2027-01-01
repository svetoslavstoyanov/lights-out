using LightsOut.Api.Common.Email;
using LightsOut.Api.Common.Settings;

namespace LightsOut.Api.Tests.Common.Email;

public class EmailTextsTests
{
    private static EmailKind Example => ExampleEmail.Kind;

    private static readonly ApiSettings Settings = new()
    {
        ProductName = "Test Product",
        ProductDomain = "test.example",
        SupportEmail = "support@test.example",
    };

    private static readonly Dictionary<string, string> Link = new()
    {
        ["displayName"] = "Ann",
        ["link"] = "http://web.test/a?token=b",
    };

    private static string English(string text = "Hello {displayName}: {link}", string more = "") =>
        $$"""
        {
          "$schema": "https://example.com",
          "home_title": "Not an email, so {anything} is fine",
          "email_example_subject": "Welcome to {productName}",
          "email_example_text": "{{text}}",
          "email_footer": "{productName}\n{productDomain}\n{supportEmail}"{{more}}
        }
        """;

    private static EmailTexts Texts(params (string Language, string Json)[] files) =>
        new(Settings, [Example], files.ToDictionary(file => file.Language, file => file.Json));

    [Fact]
    public void AnEmailHasItsValuesAndAlwaysTheFooter()
    {
        var (subject, text) = Texts(("en", English())).Write(Example, "en", Link);

        Assert.Equal("Welcome to Test Product", subject);
        Assert.Equal(
            "Hello Ann: http://web.test/a?token=b\r\n\r\nTest Product\r\ntest.example\r\nsupport@test.example\r\n",
            text);
    }

    [Fact]
    public void ALanguageUsesEnglishForWhatItDoesNotHave()
    {
        var texts = Texts(("en", English()), ("de", """{ "email_example_subject": "Willkommen" }"""));

        Assert.Equal("Willkommen", texts.Write(Example, "de", Link).Subject);
        Assert.StartsWith("Hello Ann", texts.Write(Example, "de", Link).Text, StringComparison.Ordinal);
        Assert.Equal("Welcome to Test Product", texts.Write(Example, "xx", Link).Subject);
    }

    [Theory]
    [InlineData("en", "en")]
    // Also a language that has no text of an email yet.
    [InlineData("de", "de")]
    [InlineData("xx", "en")]
    [InlineData("DE", "en")]
    public void ALanguageWithoutAMessageFileBecomesEnglish(string language, string expected) =>
        Assert.Equal(expected, Texts(("en", English()), ("de", "{}")).KnownLanguage(language));

    [Fact]
    public void AValueThatLooksLikeAPlaceholderAddsNothing()
    {
        var values = new Dictionary<string, string>(Link) { ["displayName"] = "{link}" };

        Assert.StartsWith("Hello {link}: http", Texts(("en", English())).Write(Example, "en", values).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void EscapedBracesAndBackslashesAreText() =>
        Assert.StartsWith(
            @"{link} \ http",
            Texts(("en", English(@"\\{link\\} \\\\ {link}"))).Write(Example, "en", Link).Text,
            StringComparison.Ordinal);

    [Theory]
    [InlineData("Hello {name}")]
    [InlineData("Hello {")]
    [InlineData("Hello }")]
    [InlineData("Hello {link: number}")]
    [InlineData("Hello {#b}you{/b}")]
    public void ATextThatCannotBeWrittenIsRefused(string text)
    {
        var problem = Assert.Throws<InvalidOperationException>(() => Texts(("en", English()), ("de", English(text))));

        Assert.Contains("email_example_text", problem.Message, StringComparison.Ordinal);
        Assert.Contains("de", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingEnglishTextOrOneOfNoEmailIsRefused()
    {
        Assert.Throws<InvalidOperationException>(() => Texts(("en", """{ "email_footer": "" }""")));
        Assert.Throws<InvalidOperationException>(() => Texts(("en", English(more: ", \"email_exmaple_text\": \"\""))));
        Assert.Throws<InvalidOperationException>(() => Texts(("en", English(more: ", \"email_more\": []"))));
    }

    // Making them checks every text of the real emails in every language.
    [Fact]
    public void TheMessageFilesHaveTheTextsOfEveryEmailAndTheFooter()
    {
        var files = EmailTexts.ReadFiles();
        Assert.Contains("en-XA", files.Keys);
        var texts = ExampleEmail.AddTo(files, Settings);

        foreach (var kind in EmailKind.All.Append(ExampleEmail.Kind))
        {
            foreach (var language in files.Keys)
            {
                var (subject, text) = texts.Write(kind, language, kind.Values.ToDictionary(name => name, _ => "x"));
                Assert.NotEmpty(subject);
                Assert.Contains(Settings.ProductName, text, StringComparison.Ordinal);
                Assert.Contains(Settings.ProductDomain, text, StringComparison.Ordinal);
                Assert.Contains(Settings.SupportEmail, text, StringComparison.Ordinal);
            }
        }
    }
}
