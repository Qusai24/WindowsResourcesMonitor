using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using WindowsResourceMonitor.Configuration;
using WindowsResourceMonitor.Models;

namespace WindowsResourceMonitor.Services;

public sealed class DiscordNotificationProvider(IHttpClientFactory httpClientFactory, IOptions<DiscordOptions> options)
    : INotificationProvider
{
    public const string HttpClientName = "discord";

    public string Name => "Discord";
    public bool IsEnabled => options.Value.Enabled;

    public async Task SendAsync(AlertEvent alert, CancellationToken ct)
    {
        var webhookUrl = options.Value.WebhookUrl;
        var client = httpClientFactory.CreateClient(HttpClientName);

        var color = alert.Severity switch
        {
            AlertSeverity.Critical => 0xE74C3C,
            AlertSeverity.Warning => 0xF1C40F,
            _ => 0x3498DB
        };

        var fields = new List<object>
        {
            Field("Host", alert.Hostname, true),
            Field("Type", alert.Type.ToString(), true)
        };
        if (alert.CurrentValue is { } current) fields.Add(Field("Current", AlertFormatter.FormatValue(current, alert.Unit), true));
        if (alert.Threshold is { } threshold) fields.Add(Field("Threshold", AlertFormatter.FormatValue(threshold, alert.Unit), true));
        if (!string.IsNullOrEmpty(alert.DriverName)) fields.Add(Field("Driver", alert.DriverName, false));
        foreach (var (key, value) in alert.Context.Take(15)) fields.Add(Field(key, value, true));

        var payload = new
        {
            username = "Windows Resource Monitor",
            allowed_mentions = new { parse = Array.Empty<string>() }, // never ping anyone
            embeds = new[]
            {
                new
                {
                    title = Truncate(AlertFormatter.Title(alert), 256),
                    description = Truncate(alert.Message, 2000),
                    color,
                    timestamp = alert.Timestamp.UtcDateTime.ToString("o"),
                    fields
                }
            }
        };

        try
        {
            await Retry.ExecuteAsync(async t =>
            {
                using var content = JsonContent.Create(payload);
                using var response = await client.PostAsync(webhookUrl, content, t).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
            }, Retry.IsTransientHttp, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            throw new NotificationException($"Discord webhook request failed (HTTP {(int?)ex.StatusCode ?? 0}).");
        }
        catch (TaskCanceledException)
        {
            throw new NotificationException("Discord webhook request timed out.");
        }
    }

    private static object Field(string name, string value, bool inline) =>
        new { name = Truncate(name, 256), value = Truncate(string.IsNullOrEmpty(value) ? "-" : value, 1024), inline };

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..(max - 1)] + "…";
}
