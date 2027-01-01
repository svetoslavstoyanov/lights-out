using System.Runtime.CompilerServices;
using System.Text.Json;

namespace LightsOut.Api.Tests.Common.OpenApi;

/// <summary>The file that the build writes, with the meaning agreed in contracts/openapi.yaml.</summary>
public class OpenApiTests
{
    private static JsonElement ReadDocument([CallerFilePath] string thisFile = "") =>
        JsonElement.Parse(File.ReadAllText(
            Path.Combine(Path.GetDirectoryName(thisFile)!, "../../../../openapi/v1.json")));

    [Fact]
    public void TheDocumentIsTheSameOnEveryComputer()
    {
        var document = ReadDocument();

        // Neutral, because the product name is a setting.
        Assert.Equal("Game API", document.GetProperty("info").GetProperty("title").GetString());
        Assert.Equal("v1", document.GetProperty("info").GetProperty("version").GetString());
        Assert.False(document.TryGetProperty("servers", out _));
    }

    [Fact]
    public void TheStatusOperationIsDescribed()
    {
        var operation = ReadDocument().GetProperty("paths").GetProperty("/api/v1/status").GetProperty("get");

        Assert.Equal("getStatus", operation.GetProperty("operationId").GetString());
        Assert.Equal("Status", Assert.Single(operation.GetProperty("tags").EnumerateArray()).GetString());
        var answer = operation.GetProperty("responses").GetProperty("200");
        Assert.True(answer.GetProperty("headers").TryGetProperty("Cache-Control", out _));
        Assert.Equal(
            "#/components/schemas/StatusReport",
            answer.GetProperty("content").GetProperty("application/json").GetProperty("schema")
                .GetProperty("$ref").GetString());
    }

    // The rules of the browser are generated from these.
    [Fact]
    public void TheSignUpOperationIsDescribedWithTheRulesOfItsFields()
    {
        var document = ReadDocument();
        var operation = document.GetProperty("paths").GetProperty("/api/v1/accounts").GetProperty("post");

        Assert.Equal("signUp", operation.GetProperty("operationId").GetString());
        Assert.True(operation.GetProperty("requestBody").GetProperty("required").GetBoolean());
        var answers = operation.GetProperty("responses");
        Assert.Equal(["202", "400", "429", "500"], answers.EnumerateObject().Select(answer => answer.Name).Order(StringComparer.Ordinal));
        Assert.True(answers.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _));
        var request = document.GetProperty("components").GetProperty("schemas").GetProperty("SignUpRequest");
        Assert.Equal(
            ["email", "password", "displayName", "language", "isAtLeast16", "termsVersion", "privacyVersion"],
            request.GetProperty("required").EnumerateArray().Select(one => one.GetString()));
        var fields = request.GetProperty("properties");
        Assert.All(fields.EnumerateObject(), field =>
            Assert.Equal(field.Name == "isAtLeast16" ? "boolean" : "string", field.Value.GetProperty("type").ToString()));
        Assert.Equal(("email", 254), (fields.GetProperty("email").GetProperty("format").GetString(), LimitOf("email", "maxLength")));
        Assert.Equal((12, 128), (LimitOf("password", "minLength"), LimitOf("password", "maxLength")));
        Assert.Equal((3, 20), (LimitOf("displayName", "minLength"), LimitOf("displayName", "maxLength")));
        Assert.Equal("^[ -~]+$", fields.GetProperty("password").GetProperty("pattern").GetString());
        Assert.Equal("^[A-Za-z0-9]+([-_][A-Za-z0-9]+)*$", fields.GetProperty("displayName").GetProperty("pattern").GetString());

        int LimitOf(string field, string name) => fields.GetProperty(field).GetProperty(name).GetInt32();
    }

    [Fact]
    public void TheOperationsOfEmailLinksAreDescribed()
    {
        var document = ReadDocument();
        var paths = document.GetProperty("paths");
        var ask = paths.GetProperty("/api/v1/confirmation-emails").GetProperty("post");
        var check = paths.GetProperty("/api/v1/email-link-checks").GetProperty("post");

        Assert.Equal(
            ("requestConfirmationEmail", "checkEmailLink"),
            (ask.GetProperty("operationId").GetString(), check.GetProperty("operationId").GetString()));
        Assert.Equal(["202", "400", "429", "500"], CodesOf(ask));
        Assert.Equal(["200", "400", "500"], CodesOf(check));
        var schemas = document.GetProperty("components").GetProperty("schemas");
        var email = schemas.GetProperty("EmailRequest").GetProperty("properties").GetProperty("email");
        Assert.Equal(
            ("string", "email", 254),
            (email.GetProperty("type").ToString(), email.GetProperty("format").GetString(), email.GetProperty("maxLength").GetInt32()));
        var request = schemas.GetProperty("EmailLinkCheckRequest");
        Assert.Equal(["token", "purpose"], TextsOf(request.GetProperty("required")));
        Assert.Equal(100, request.GetProperty("properties").GetProperty("token").GetProperty("maxLength").GetInt32());
        // Not "or null", which the generated client would allow.
        Assert.Equal(
            "#/components/schemas/EmailLinkPurpose",
            request.GetProperty("properties").GetProperty("purpose").GetProperty("$ref").GetString());
        Assert.Equal(["confirmEmail", "resetPassword"], TextsOf(schemas.GetProperty("EmailLinkPurpose").GetProperty("enum")));
        Assert.Equal(
            ["valid", "used", "replaced", "expired", "unknown"], TextsOf(schemas.GetProperty("EmailLinkState").GetProperty("enum")));

        static IEnumerable<string> CodesOf(JsonElement operation) =>
            operation.GetProperty("responses").EnumerateObject().Select(answer => answer.Name).Order(StringComparer.Ordinal);
        static IEnumerable<string?> TextsOf(JsonElement list) => list.EnumerateArray().Select(one => one.GetString());
    }

    [Fact]
    public void TheOperationThatAsksForAResetIsDescribed()
    {
        var operation = ReadDocument().GetProperty("paths").GetProperty("/api/v1/password-reset-emails").GetProperty("post");

        Assert.Equal("requestPasswordResetEmail", operation.GetProperty("operationId").GetString());
        var answers = operation.GetProperty("responses");
        Assert.Equal(["202", "400", "429", "500"], answers.EnumerateObject().Select(answer => answer.Name).Order(StringComparer.Ordinal));
        Assert.True(answers.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _));
        Assert.Equal(
            "#/components/schemas/EmailRequest",
            operation.GetProperty("requestBody").GetProperty("content").GetProperty("application/json")
                .GetProperty("schema").GetProperty("$ref").GetString());
    }

    [Fact]
    public void TheResetOperationIsDescribed()
    {
        var document = ReadDocument();
        var operation = document.GetProperty("paths").GetProperty("/api/v1/password-resets").GetProperty("post");

        Assert.Equal("resetPassword", operation.GetProperty("operationId").GetString());
        var answers = operation.GetProperty("responses");
        Assert.Equal(["204", "400", "500"], answers.EnumerateObject().Select(answer => answer.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            "validation_failed or one of the link codes", answers.GetProperty("400").GetProperty("description").GetString());
        var request = document.GetProperty("components").GetProperty("schemas").GetProperty("ResetPasswordRequest");
        Assert.Equal(["token", "password"], request.GetProperty("required").EnumerateArray().Select(one => one.GetString()));
        var fields = request.GetProperty("properties");
        Assert.Equal(100, fields.GetProperty("token").GetProperty("maxLength").GetInt32());
    }

    [Fact]
    public void TheConfirmOperationIsDescribed()
    {
        var document = ReadDocument();
        var operation = document.GetProperty("paths").GetProperty("/api/v1/email-confirmations").GetProperty("post");

        Assert.Equal("confirmEmail", operation.GetProperty("operationId").GetString());
        var answers = operation.GetProperty("responses");
        Assert.Equal(["204", "400", "429", "500"], answers.EnumerateObject().Select(answer => answer.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            "validation_failed, wrong_password, or one of the link codes",
            answers.GetProperty("400").GetProperty("description").GetString());
        Assert.Equal("login_locked or too_many_requests", answers.GetProperty("429").GetProperty("description").GetString());
        Assert.True(answers.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _));
        var request = document.GetProperty("components").GetProperty("schemas").GetProperty("ConfirmEmailRequest");
        Assert.Equal(["token", "password"], request.GetProperty("required").EnumerateArray().Select(one => one.GetString()));
        var fields = request.GetProperty("properties");
        Assert.Equal(100, fields.GetProperty("token").GetProperty("maxLength").GetInt32());
        // The rules for new passwords do not count here.
        Assert.Equal(
            ["type", "maxLength"], fields.GetProperty("password").EnumerateObject().Select(rule => rule.Name).Order(StringComparer.Ordinal).Reverse());
        Assert.Equal(128, fields.GetProperty("password").GetProperty("maxLength").GetInt32());
    }

    [Fact]
    public void TheLogInOperationIsDescribed()
    {
        var document = ReadDocument();
        var operation = document.GetProperty("paths").GetProperty("/api/v1/sessions").GetProperty("post");

        Assert.Equal("logIn", operation.GetProperty("operationId").GetString());
        Assert.Equal("Sessions", Assert.Single(operation.GetProperty("tags").EnumerateArray()).GetString());
        Assert.False(operation.TryGetProperty("security", out _));
        var answers = operation.GetProperty("responses");
        Assert.Equal(["204", "400", "401", "429", "500"], answers.EnumerateObject().Select(answer => answer.Name).Order(StringComparer.Ordinal));
        Assert.True(answers.GetProperty("204").GetProperty("headers").TryGetProperty("Set-Cookie", out _));
        Assert.StartsWith("invalid_credentials", answers.GetProperty("401").GetProperty("description").GetString(), StringComparison.Ordinal);
        Assert.Equal("login_locked or too_many_requests", answers.GetProperty("429").GetProperty("description").GetString());
        Assert.True(answers.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _));
        var request = document.GetProperty("components").GetProperty("schemas").GetProperty("LogInRequest");
        Assert.Equal(
            ["email", "password", "stayLoggedIn"], request.GetProperty("required").EnumerateArray().Select(one => one.GetString()));
        var fields = request.GetProperty("properties");
        Assert.Equal("email", fields.GetProperty("email").GetProperty("format").GetString());
        Assert.Equal(254, fields.GetProperty("email").GetProperty("maxLength").GetInt32());
        // The rules for new passwords do not count here.
        Assert.Equal(
            ["maxLength", "type"], fields.GetProperty("password").EnumerateObject().Select(rule => rule.Name).Order(StringComparer.Ordinal));
        Assert.Equal(128, fields.GetProperty("password").GetProperty("maxLength").GetInt32());
        Assert.Equal("boolean", fields.GetProperty("stayLoggedIn").GetProperty("type").ToString());
    }

    [Fact]
    public void TheAccountOperationIsDescribed()
    {
        var document = ReadDocument();
        var operation = document.GetProperty("paths").GetProperty("/api/v1/account").GetProperty("get");

        Assert.Equal("getAccount", operation.GetProperty("operationId").GetString());
        Assert.Equal("Accounts", Assert.Single(operation.GetProperty("tags").EnumerateArray()).GetString());
        Assert.Equal("""[{"session":[]}]""", JsonSerializer.Serialize(operation.GetProperty("security")));
        var answers = operation.GetProperty("responses");
        Assert.Equal(["200", "401", "500"], answers.EnumerateObject().Select(answer => answer.Name).Order(StringComparer.Ordinal));
        Assert.Equal("not_logged_in", answers.GetProperty("401").GetProperty("description").GetString());
        var account = document.GetProperty("components").GetProperty("schemas").GetProperty("AccountDetails");
        Assert.Equal(["displayName", "email"], account.GetProperty("required").EnumerateArray().Select(one => one.GetString()));
        Assert.All(account.GetProperty("properties").EnumerateObject(), field =>
            Assert.Equal("string", field.Value.GetProperty("type").ToString()));
    }

    [Fact]
    public void TheOperationThatChangesThePasswordIsDescribed()
    {
        var document = ReadDocument();
        var operation = document.GetProperty("paths").GetProperty("/api/v1/password-changes").GetProperty("post");

        Assert.Equal("changePassword", operation.GetProperty("operationId").GetString());
        Assert.Equal("Set a new password and end all other sessions", operation.GetProperty("summary").GetString());
        Assert.Equal("Accounts", Assert.Single(operation.GetProperty("tags").EnumerateArray()).GetString());
        Assert.Equal("""[{"session":[]}]""", JsonSerializer.Serialize(operation.GetProperty("security")));
        Assert.True(operation.GetProperty("requestBody").GetProperty("required").GetBoolean());
        var answers = operation.GetProperty("responses");
        Assert.Equal(
            [
                ("204", "Changed. The session goes on with a new key, and the old one stops working."),
                ("400", "validation_failed, bad_request or wrong_password"),
                ("401", "not_logged_in"),
                ("429", "login_locked or too_many_requests"),
                ("500", "Unexpected failure. Nothing has changed."),
            ],
            answers.EnumerateObject().Select(one => (one.Name, one.Value.GetProperty("description").GetString()!))
                .OrderBy(one => one.Name, StringComparer.Ordinal));
        Assert.Equal(
            "The session cookie, described in web.md of 002-accounts",
            answers.GetProperty("204").GetProperty("headers").GetProperty("Set-Cookie").GetProperty("description").GetString());
        Assert.True(answers.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _));
        var request = document.GetProperty("components").GetProperty("schemas").GetProperty("ChangePasswordRequest");
        Assert.Equal(
            ["currentPassword", "newPassword"], request.GetProperty("required").EnumerateArray().Select(one => one.GetString()));
        // The rules for new passwords do not count for the current one.
        var current = request.GetProperty("properties").GetProperty("currentPassword");
        Assert.Equal(["maxLength", "type"], current.EnumerateObject().Select(rule => rule.Name).Order(StringComparer.Ordinal));
        Assert.Equal(128, current.GetProperty("maxLength").GetInt32());
    }

    [Fact]
    public void TheOperationThatChangesTheDisplayNameIsDescribed()
    {
        var document = ReadDocument();
        var operation = document.GetProperty("paths").GetProperty("/api/v1/display-name-changes").GetProperty("post");

        Assert.Equal("changeDisplayName", operation.GetProperty("operationId").GetString());
        Assert.Equal("Change the display name of the logged-in player", operation.GetProperty("summary").GetString());
        Assert.Equal(
            "Every request counts towards the limit of the account, also one that is refused.",
            operation.GetProperty("description").GetString());
        Assert.Equal("Accounts", Assert.Single(operation.GetProperty("tags").EnumerateArray()).GetString());
        Assert.Equal("""[{"session":[]}]""", JsonSerializer.Serialize(operation.GetProperty("security")));
        Assert.True(operation.GetProperty("requestBody").GetProperty("required").GetBoolean());
        var answers = operation.GetProperty("responses");
        Assert.Equal(
            [
                ("204", "Changed"),
                ("400", "validation_failed or bad_request"),
                ("401", "not_logged_in"),
                ("429", "too_many_requests"),
                ("500", "Unexpected failure. Nothing has changed."),
            ],
            answers.EnumerateObject().Select(one => (one.Name, one.Value.GetProperty("description").GetString()!))
                .OrderBy(one => one.Name, StringComparer.Ordinal));
        Assert.True(answers.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _));
        var request = document.GetProperty("components").GetProperty("schemas").GetProperty("ChangeDisplayNameRequest");
        Assert.Equal("displayName", Assert.Single(request.GetProperty("required").EnumerateArray()).GetString());
        Assert.Equal("displayName", Assert.Single(request.GetProperty("properties").EnumerateObject()).Name);
    }

    [Fact]
    public void ANewPasswordOrDisplayNameHasTheSameRulesEverywhere()
    {
        var schemas = ReadDocument().GetProperty("components").GetProperty("schemas");

        var signUp = RulesOf("SignUpRequest", "password");
        Assert.Contains("\"minLength\"", signUp, StringComparison.Ordinal);
        Assert.Equal(signUp, RulesOf("ResetPasswordRequest", "password"));
        Assert.Equal(signUp, RulesOf("ChangePasswordRequest", "newPassword"));
        var name = RulesOf("SignUpRequest", "displayName");
        Assert.Contains("\"pattern\"", name, StringComparison.Ordinal);
        Assert.Equal(name, RulesOf("ChangeDisplayNameRequest", "displayName"));

        string RulesOf(string request, string field) =>
            schemas.GetProperty(request).GetProperty("properties").GetProperty(field).GetRawText();
    }

    [Fact]
    public void TheDeletionOperationIsDescribed()
    {
        var document = ReadDocument();
        var operation = document.GetProperty("paths").GetProperty("/api/v1/account-deletions").GetProperty("post");

        Assert.Equal("deleteAccount", operation.GetProperty("operationId").GetString());
        Assert.Equal("Delete the account of the logged-in player for good", operation.GetProperty("summary").GetString());
        Assert.Equal(
            "A POST, because the content of a DELETE has no meaning in HTTP.", operation.GetProperty("description").GetString());
        Assert.Equal("Accounts", Assert.Single(operation.GetProperty("tags").EnumerateArray()).GetString());
        Assert.Equal("""[{"session":[]}]""", JsonSerializer.Serialize(operation.GetProperty("security")));
        Assert.True(operation.GetProperty("requestBody").GetProperty("required").GetBoolean());
        var answers = operation.GetProperty("responses");
        Assert.Equal(
            [
                ("204", "Deleted. All sessions have ended."),
                ("400", "validation_failed, bad_request or wrong_password"),
                ("401", "not_logged_in"),
                ("429", "login_locked or too_many_requests"),
                ("500", "Unexpected failure. Nothing has changed."),
            ],
            answers.EnumerateObject().Select(one => (one.Name, one.Value.GetProperty("description").GetString()!))
                .OrderBy(one => one.Name, StringComparer.Ordinal));
        Assert.Equal(
            "Removes the session cookie",
            answers.GetProperty("204").GetProperty("headers").GetProperty("Set-Cookie").GetProperty("description").GetString());
        Assert.True(answers.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _));
        var request = document.GetProperty("components").GetProperty("schemas").GetProperty("DeleteAccountRequest");
        Assert.Equal("password", Assert.Single(request.GetProperty("required").EnumerateArray()).GetString());
        var password = Assert.Single(request.GetProperty("properties").EnumerateObject()).Value;
        // The rules for new passwords do not count here.
        Assert.Equal(["maxLength", "type"], password.EnumerateObject().Select(rule => rule.Name).Order(StringComparer.Ordinal));
        Assert.Equal(128, password.GetProperty("maxLength").GetInt32());
    }

    [Fact]
    public void TheLogOutOperationIsDescribed()
    {
        var operation = ReadDocument().GetProperty("paths").GetProperty("/api/v1/sessions/current").GetProperty("delete");

        Assert.Equal("logOut", operation.GetProperty("operationId").GetString());
        Assert.Equal("Sessions", Assert.Single(operation.GetProperty("tags").EnumerateArray()).GetString());
        Assert.Equal("""[{"session":[]}]""", JsonSerializer.Serialize(operation.GetProperty("security")));
        var answers = operation.GetProperty("responses");
        Assert.Equal(["204", "401", "500"], answers.EnumerateObject().Select(answer => answer.Name).Order(StringComparer.Ordinal));
        Assert.Equal("not_logged_in", answers.GetProperty("401").GetProperty("description").GetString());
    }

    // Only declared answers reach the generated client.
    [Fact]
    public void EveryOperationDeclaresItsErrorAnswers()
    {
        var operations = ReadDocument().GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject()
                .Select(operation => (Name: $"{operation.Name} {path.Name}", operation.Value)))
            .ToArray();

        Assert.NotEmpty(operations);
        Assert.All(operations, operation =>
        {
            var answers = operation.Value.GetProperty("responses");
            // Everything can fail unexpectedly, and a request with a body or values can be wrong.
            Assert.True(answers.TryGetProperty("500", out _), $"{operation.Name} does not declare 500");
            if (operation.Value.TryGetProperty("requestBody", out _) || operation.Value.TryGetProperty("parameters", out _))
            {
                Assert.True(answers.TryGetProperty("400", out _), $"{operation.Name} does not declare 400");
            }

            Assert.All(answers.EnumerateObject().Where(answer => answer.Name[0] is '4' or '5'), answer =>
            {
                var content = Assert.Single(answer.Value.GetProperty("content").EnumerateObject());
                Assert.Equal("application/problem+json", content.Name);
                Assert.Equal(
                    "#/components/schemas/ApiError",
                    content.Value.GetProperty("schema").GetProperty("$ref").GetString());
            });
        });
    }

    // As agreed in contracts/openapi.yaml.
    [Fact]
    public void AnErrorHasTheAgreedFields()
    {
        var error = ReadDocument().GetProperty("components").GetProperty("schemas").GetProperty("ApiError");

        Assert.Equal(
            ["status", "code", "traceId"],
            error.GetProperty("required").EnumerateArray().Select(one => one.GetString()));
        var fields = error.GetProperty("properties");
        Assert.Equal("integer", fields.GetProperty("status").GetProperty("type").GetString());
        Assert.Equal("^[0-9a-f]{32}$", fields.GetProperty("traceId").GetProperty("pattern").GetString());
        var errors = fields.GetProperty("errors");
        // Left out when there are none, never null.
        Assert.Equal("object", errors.GetProperty("type").ToString());
        Assert.Equal("array", errors.GetProperty("additionalProperties").GetProperty("type").GetString());
        var retryAfter = fields.GetProperty("retryAfter");
        Assert.Equal("integer", retryAfter.GetProperty("type").ToString());
        Assert.Equal(1, retryAfter.GetProperty("minimum").GetInt32());
    }

    [Fact]
    public void AComponentStateIsOneOfTwoTexts()
    {
        var state = ReadDocument().GetProperty("components").GetProperty("schemas").GetProperty("ComponentState");

        Assert.Equal("string", state.GetProperty("type").GetString());
        Assert.Equal(["ok", "unavailable"], state.GetProperty("enum").EnumerateArray().Select(one => one.GetString()));
    }
}
