using LightsOut.Api.Accounts;
using LightsOut.Api.Common;
using LightsOut.Api.Common.Cleanup;
using LightsOut.Api.Common.Email;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Logging;
using LightsOut.Api.Common.OpenApi;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Common.Settings;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Sessions.Repositories;
using LightsOut.Api.Features.Sessions.Services;
using LightsOut.Api.Features.Status;
using LightsOut.Api.Features.Status.Services;
using LightsOut.Api.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.AddLogs();
builder.Services.AddApiErrors();
builder.Services.AddApiControllers();
builder.Services.AddApiSettings(ApiSettingsExtensions.IsDocumentBuild);
builder.Services.AddApiDocument();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddVisitorAddress();
builder.Services.AddConnectionLimits();
builder.Services.AddSingleton<AccountLimits>();
builder.Services.AddSingleton<LoginLock>();
builder.Services.AddEmails();
builder.Services.AddPasswords();
builder.Services.AddAccounts();
builder.Services.AddSessions();
builder.Services.AddDbContextFactory<AppDbContext>((services, options) =>
    options
        .UseNpgsql(services.GetRequiredService<IOptions<ApiSettings>>().Value.DatabaseConnection)
        // One line for each request is enough, not one for each query too.
        .ConfigureWarnings(events => events.Log((RelationalEventId.CommandExecuted, LogLevel.Debug))));
builder.Services.AddSingleton<DatabaseCheck>();
// The cleanup runs them in this order.
builder.Services.AddSingleton<ICleanup, AccountCleanup>();
builder.Services.AddSingleton<ICleanup, SessionCleanup>();
builder.Services.AddSingleton<ICleanup, DeletedAccountCleanup>();
builder.Services.AddSingleton<ICleanup, SecurityRecordCleanup>();
// After the emails, because .NET stops the last service first and the emails use all the time that is left.
builder.Services.AddHostedService<CleanupService>();
builder.Services.AddHostedService<LimitCleanup>();

var app = builder.Build();

app.UseVisitorAddress();
app.UseRequestLog();
app.UseApiErrors();
app.UseSessions();
app.UseAccountLimits();

var api = app.MapApiGroup();
api.MapStatus();
api.MapAccounts();
api.MapSessions();
app.MapControllers();

app.Run();
