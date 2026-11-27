using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Options;
using WindowsResourceMonitor.Configuration;
using WindowsResourceMonitor.Hubs;
using WindowsResourceMonitor.Models;
using WindowsResourceMonitor.Services;

const string ServiceName = "WindowsResourceMonitor";

var isService = WindowsServiceHelpers.IsWindowsService();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = isService ? AppContext.BaseDirectory : null
});

builder.Host.UseWindowsService(o => o.ServiceName = ServiceName);
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(20));

// ------------------------------------------------------------------ configuration
var config = builder.Configuration;

builder.Services.AddOptions<MonitoringOptions>()
    .Bind(config.GetSection(MonitoringOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<AlertOptions>()
    .Bind(config.GetSection(AlertOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<NtfyOptions>()
    .Bind(config.GetSection(NtfyOptions.SectionName)).ValidateOnStart();
builder.Services.AddOptions<DiscordOptions>()
    .Bind(config.GetSection(DiscordOptions.SectionName)).ValidateOnStart();
builder.Services.AddOptions<EmailOptions>()
    .Bind(config.GetSection(EmailOptions.SectionName)).ValidateOnStart();
builder.Services.AddOptions<DashboardOptions>()
    .Bind(config.GetSection(DashboardOptions.SectionName)).ValidateOnStart();
builder.Services.AddSingleton<SettingsService>();
builder.Services.AddSingleton<IValidateOptions<NtfyOptions>, NtfyOptionsValidator>();
builder.Services.AddSingleton<IValidateOptions<DiscordOptions>, DiscordOptionsValidator>();
builder.Services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();
builder.Services.AddSingleton<IValidateOptions<DashboardOptions>, DashboardOptionsValidator>();

// ------------------------------------------------------------------ JSON / SignalR
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSignalR(o =>
{
    o.EnableDetailedErrors = builder.Environment.IsDevelopment();
    o.MaximumReceiveMessageSize = 32 * 1024;
})
    .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// ------------------------------------------------------------------ outbound HTTP (IHttpClientFactory)
void AddOutboundClient(string name) =>
    builder.Services.AddHttpClient(name, c => c.Timeout = TimeSpan.FromSeconds(15))
        .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        });

AddOutboundClient(NtfyNotificationProvider.HttpClientName);
AddOutboundClient(DiscordNotificationProvider.HttpClientName);

// ------------------------------------------------------------------ services & logging
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<DashboardState>();
builder.Services.AddSingleton<ILoggerProvider, ServiceLogProvider>();
builder.Services.AddSingleton<IResourceMonitor, ResourceMonitor>();
builder.Services.AddSingleton<IDriverMonitor, DriverMonitor>();

builder.Services.AddSingleton<INotificationProvider, NtfyNotificationProvider>();
builder.Services.AddSingleton<INotificationProvider, DiscordNotificationProvider>();
builder.Services.AddSingleton<INotificationProvider, EmailNotificationProvider>();
builder.Services.AddSingleton<INotificationService, NotificationService>();

builder.Services.AddSingleton<AlertService>();
builder.Services.AddSingleton<IAlertService>(sp => sp.GetRequiredService<AlertService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<AlertService>());
builder.Services.AddHostedService<MonitoringWorker>();

// ------------------------------------------------------------------ pipeline
var app = builder.Build();

try
{
    var dashboard = app.Services.GetRequiredService<IOptions<DashboardOptions>>().Value;
    app.Urls.Add(dashboard.Url);

    app.Use(async (ctx, next) =>
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "DENY";
        h["Referrer-Policy"] = "no-referrer";
        h["Content-Security-Policy"] =
            "default-src 'self'; script-src 'self' https://cdn.jsdelivr.net; style-src 'self' 'unsafe-inline'; " +
            "img-src 'self' data:; connect-src 'self' ws: wss:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
        await next();
    });

    app.UseDefaultFiles();
    app.UseStaticFiles();

    app.MapHub<MonitoringHub>("/hubs/monitoring");

    // -------------------------------------------------------------- REST API
    app.MapGet("/api/health", (DashboardState state) =>
    {
        var snap = state.GetSnapshot();
        var payload = new
        {
            status = snap.Status,
            detail = snap.StatusDetail,
            hostname = snap.Hostname,
            startedAt = snap.StartedAt,
            lastUpdate = snap.LastUpdate,
            uptimeSeconds = Environment.TickCount64 / 1000L
        };

        return snap.Status == "Degraded"
            ? Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable)
            : Results.Ok(payload);
    });

    app.MapGet("/api/snapshot", (DashboardState state) => Results.Ok(state.GetSnapshot()));

    app.MapGet("/api/metrics", (DashboardState state) =>
    {
        var metrics = state.GetSnapshot().Metrics;
        return metrics is not null
            ? Results.Ok(metrics)
            : Results.Json(new { message = "Metrics not yet collected." }, statusCode: StatusCodes.Status503ServiceUnavailable);
    });

    app.MapGet("/api/drivers", (DashboardState state, string? stateFilter, string? q) =>
    {
        var update = state.GetSnapshot().Drivers;
        IEnumerable<DriverInfo> list = update.Drivers;

        if (!string.IsNullOrWhiteSpace(stateFilter) && !stateFilter.Equals("all", StringComparison.OrdinalIgnoreCase))
            list = list.Where(d => d.State.Equals(stateFilter, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(q))
            list = list.Where(d =>
                d.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                d.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (d.PathName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));

        var filtered = list.ToArray();
        return Results.Ok(new
        {
            update.Timestamp,
            total = update.Total,
            running = update.Running,
            stopped = update.Stopped,
            matched = filtered.Length,
            drivers = filtered
        });
    });

    app.MapGet("/api/alerts", (DashboardState state) => Results.Ok(state.GetSnapshot().RecentAlerts));

    app.MapGet("/api/logs", (DashboardState state, string? level, int? limit) =>
        Results.Ok(state.GetLogs(level, limit ?? 100)));

    app.MapGet("/api/settings", (SettingsService settings) => Results.Ok(settings.GetCurrent()));

    app.MapPost("/api/settings", async (HttpContext ctx, AppSettingsDto dto, SettingsService settings) =>
    {
        if (ctx.Request.Headers["X-Requested-With"] != "dashboard")
            return Results.Json(new { success = false, message = "Missing or invalid X-Requested-With header." },
                statusCode: StatusCodes.Status400BadRequest);

        var (success, message) = await settings.UpdateAsync(dto, ctx.RequestAborted);
        return success
            ? Results.Ok(new { success, message })
            : Results.BadRequest(new { success, message });
    });

    app.MapPost("/api/alerts/test", async (HttpContext ctx, IAlertService alerts) =>
    {
        if (ctx.Request.Headers["X-Requested-With"] != "dashboard")
            return Results.Json(new TestAlertResponse(false, "Missing or invalid X-Requested-With header.", []),
                statusCode: StatusCodes.Status400BadRequest);

        if (ctx.Request.ContentLength is > 1024)
            return Results.Json(new TestAlertResponse(false, "Request body too large.", []),
                statusCode: StatusCodes.Status413PayloadTooLarge);

        var outcome = await alerts.SendTestAlertAsync(ctx.RequestAborted);

        if (outcome.Throttled)
        {
            ctx.Response.Headers.RetryAfter = outcome.RetryAfterSeconds.ToString();
            return Results.Json(
                new TestAlertResponse(false, $"Please wait {outcome.RetryAfterSeconds}s before sending another test alert.", []),
                statusCode: StatusCodes.Status429TooManyRequests);
        }

        if (outcome.Results.Count == 0)
            return Results.Json(
                new TestAlertResponse(false, "No notification provider is enabled. Enable ntfy, Discord or Email in appsettings.json.", []),
                statusCode: StatusCodes.Status409Conflict);

        var failed = outcome.Results.Where(r => !r.Success).ToList();
        if (failed.Count == 0)
            return Results.Ok(new TestAlertResponse(true, "Test alert sent to all enabled providers.", outcome.Results));

        return Results.Json(
            new TestAlertResponse(false, $"{failed.Count} of {outcome.Results.Count} provider(s) failed.", outcome.Results),
            statusCode: StatusCodes.Status502BadGateway);
    });

    app.Lifetime.ApplicationStarted.Register(() =>
        app.Logger.LogInformation("Dashboard & REST API listening on {Url}", dashboard.Url));

    await app.RunAsync();
    return 0;
}
catch (Exception ex) when (CollectConfigFailures(ex).Any())
{
    app.Logger.LogCritical("Invalid configuration, service cannot start: {Failures}",
        string.Join(" | ", CollectConfigFailures(ex)));
    return 1;
}
catch (Exception ex)
{
    app.Logger.LogCritical(ex, "Fatal error; service is terminating.");
    return 1;
}

static IEnumerable<string> CollectConfigFailures(Exception ex) => ex switch
{
    OptionsValidationException ove => ove.Failures,
    AggregateException agg => agg.InnerExceptions.SelectMany(CollectConfigFailures),
    _ => []
};