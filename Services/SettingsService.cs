using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using WindowsResourceMonitor.Configuration;
using WindowsResourceMonitor.Hubs;

namespace WindowsResourceMonitor.Services;

public sealed record AppSettingsDto(
    MonitoringOptions Monitoring,
    AlertOptions Alerts,
    JsonObject? Ntfy = null,
    JsonObject? Discord = null,
    JsonObject? Email = null);

public sealed class SettingsService(
    IHostEnvironment env,
    IOptionsMonitor<MonitoringOptions> monitoringMonitor,
    IOptionsMonitor<AlertOptions> alertMonitor,
    DashboardState state,
    IHubContext<MonitoringHub, IMonitoringClient> hub,
    ILogger<SettingsService> logger)
{
    private static readonly JsonSerializerOptions WriteJsonOptions = new() { WriteIndented = true };
    private readonly Lock _fileLock = new();

    public AppSettingsDto GetCurrent()
    {
        var root = ReadRoot();
        return new AppSettingsDto(
            monitoringMonitor.CurrentValue,
            alertMonitor.CurrentValue,
            root["Ntfy"]?.DeepClone().AsObject() ?? new JsonObject(),
            root["Discord"]?.DeepClone().AsObject() ?? new JsonObject(),
            root["Email"]?.DeepClone().AsObject() ?? new JsonObject());
    }

    public async Task<(bool Success, string Message)> UpdateAsync(AppSettingsDto dto, CancellationToken ct)
    {
        var errors = new List<string>();
        Validate(dto.Monitoring, errors);
        Validate(dto.Alerts, errors);

        if (errors.Count > 0)
            return (false, string.Join(" ", errors));

        var path = Path.Combine(env.ContentRootPath, "appsettings.json");

        try
        {
            lock (_fileLock)
            {
                var root = ReadRoot();
                root[MonitoringOptions.SectionName] = JsonSerializer.SerializeToNode(dto.Monitoring);
                root[AlertOptions.SectionName] = JsonSerializer.SerializeToNode(dto.Alerts);

                MergeSection(root, "Ntfy", dto.Ntfy);
                MergeSection(root, "Discord", dto.Discord);
                MergeSection(root, "Email", dto.Email);

                File.WriteAllText(path, root.ToJsonString(WriteJsonOptions));
            }

            logger.LogInformation("Updated telemetry and alert channel settings from web dashboard.");

            await Task.Delay(250, ct);
            await hub.Clients.All.Snapshot(state.GetSnapshot());

            return (true, $"Saved to {path} and applied live.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to save settings to {Path}.", path);
            return (false, $"Failed to save settings: {ex.Message}");
        }
    }

    private JsonObject ReadRoot()
    {
        var path = Path.Combine(env.ContentRootPath, "appsettings.json");
        if (!File.Exists(path)) return new JsonObject();

        var raw = File.ReadAllText(path);
        return JsonNode.Parse(raw, documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        })?.AsObject() ?? new JsonObject();
    }

    private static void MergeSection(JsonObject root, string sectionName, JsonObject? incoming)
    {
        if (incoming is null) return;
        var existing = root[sectionName]?.AsObject() ?? new JsonObject();
        foreach (var kv in incoming)
            existing[kv.Key] = kv.Value?.DeepClone();
        root[sectionName] = existing;
    }

    private static void Validate(object target, List<string> errors)
    {
        var results = new List<ValidationResult>();
        if (!Validator.TryValidateObject(target, new ValidationContext(target), results, validateAllProperties: true))
        {
            foreach (var r in results)
                if (!string.IsNullOrWhiteSpace(r.ErrorMessage))
                    errors.Add(r.ErrorMessage);
        }
    }
}