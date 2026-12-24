using LightsOut.Api.Data;
using LightsOut.Api.Settings;
using LightsOut.Api.Status;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApiSettings(ApiSettingsExtensions.IsDocumentBuild);
builder.Services.AddDbContextFactory<AppDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<IOptions<ApiSettings>>().Value.DatabaseConnection));
builder.Services.AddSingleton<DatabaseCheck>();

var app = builder.Build();

app.MapStatus();

app.Run();
