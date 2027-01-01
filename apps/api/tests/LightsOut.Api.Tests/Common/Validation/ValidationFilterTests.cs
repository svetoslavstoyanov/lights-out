using System.Text;
using System.Text.Json;
using FluentValidation;
using LightsOut.Api.Common.Validation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Common.Validation;

/// <summary>The wrong fields of a request to a controller.</summary>
public sealed class ValidationFilterTests : IAsyncDisposable
{
    private readonly TestApi _api = new();
    private readonly WebApplicationFactory<Program> _app;

    public ValidationFilterTests() =>
        _app = _api.WithControllers();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
    }

    [Theory]
    // A rule without a code, a field inside another and one in a list, with the names of the request.
    [InlineData("teams", """{"name":"AB","size":11,"base":{"cityName":"Far too long"},"drivers":[{"nick":"Ada"},{"nick":"A"}]}""",
        """{"name":["too_short"],"size":["invalid"],"base.cityName":["too_long"],"drivers[1].nick":["too_short"]}""")]
    // The fields of the request itself come before the one that it inherits.
    [InlineData("tickets", """{"email":"a","code":"A"}""", """{"code":["too_short","invalid_characters"],"email":["invalid_email"]}""")]
    public async Task InvalidFieldsAreListedWithTheirCodesInTheirOrder(string path, string body, string errors)
    {
        using var client = _app.CreateClient();
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(new Uri($"/api/v1/test/{path}", UriKind.Relative), content, Cancel);

        Assert.Equal(400, (int)response.StatusCode);
        var error = JsonElement.Parse(await response.Content.ReadAsStringAsync(Cancel));
        Assert.Equal("validation_failed", error.GetProperty("code").GetString());
        Assert.Equal(errors, error.GetProperty("errors").GetRawText());
    }

    // The filter checks only bodies, and MVC checks nothing.
    [Fact]
    public void NoActionTakesARequestModelThatIsNotItsBody() =>
        Assert.Empty(_api.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .SelectMany(action => action.Parameters.Concat(action.BoundProperties), (action, one) => (action, one))
            .Where(found => found.one.ParameterType is { IsEnum: false } type && type.Assembly == typeof(Program).Assembly
                && found.one.BindingInfo?.BindingSource is var source
                && source != BindingSource.Body && source?.IsFromRequest != false)
            .Select(found => $"{found.action.DisplayName}: {found.one.Name}"));

    // A browser that hangs up must not stop a password change or a deletion.
    [Fact]
    public async Task ARequestIsCheckedAndGoesOnWhenTheBrowserHangsUp()
    {
        var body = new ParameterDescriptor
        {
            Name = "team",
            ParameterType = typeof(Team),
            BindingInfo = new() { BindingSource = BindingSource.Body },
        };
        await using var services = new ServiceCollection()
            .AddSingleton<IValidator<Team>, TeamRules>().BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services, RequestAborted = new(canceled: true) };
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor { Parameters = [body] });
        var arguments = new Dictionary<string, object?> { ["team"] = new Team { Name = "Ada" } };
        var goesOn = false;

        await new ValidationFilter().OnActionExecutionAsync(new(action, [], arguments, this), () =>
        {
            goesOn = true;
            return Task.FromResult(new ActionExecutedContext(action, [], this));
        });

        Assert.True(goesOn);
    }
}
