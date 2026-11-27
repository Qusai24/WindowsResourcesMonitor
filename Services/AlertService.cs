using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using WindowsResourceMonitor.Configuration;
using WindowsResourceMonitor.Hubs;
using WindowsResourceMonitor.Models;

namespace WindowsResourceMonitor.Services;

public sealed record TestAlertOutcome(bool Throttled, int RetryAfterSeconds, IReadOnlyList<NotificationResult> Results);

public interface IAlertService
{
    Task EvaluateMetricsAsync(SystemMetrics metrics, CancellationToken ct);
    Task RaiseDriversStoppedAsync(IReadOnlyList<DriverInfo> stopped, CancellationToken ct);
    Task<TestAlertOutcome> SendTestAlertAsync(CancellationToken ct);
}

public sealed class AlertService(
    IOptionsMonitor<MonitoringOptions> monitoringOptions,
    IOptionsMonitor<AlertOptions> alertOptions,
    IOptions<DashboardOptions> dashboardOptions,
    INotificationService notifications,
    DashboardState state,
    IHubContext<MonitoringHub, IMonitoringClient> hub,
    TimeProvider timeProvider,
    ILogger<AlertService> logger) : BackgroundService, IAlertService
{
    private static readonly TimeSpan TestAlertCooldown = TimeSpan.FromSeconds(10);

    private readonly CooldownTracker _cooldowns = new(timeProvider);
    private readonly CooldownTracker _testCooldown = new(timeProvider);

    private readonly Channel<AlertEvent> _queue = Channel.CreateBounded<AlertEvent>(
        new BoundedChannelOptions(100)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true
        });

    public async Task EvaluateMetricsAsync(SystemMetrics metrics, CancellationToken ct)
    {
        var mon = monitoringOptions.CurrentValue;
        var alerts = alertOptions.CurrentValue;
        var ctx = BuildContext(metrics);

        if (metrics.CpuPercent > mon.CpuThresholdPercent)
        {
            await TryRaiseAsync(new AlertEvent
            {
                Key = "cpu-high",
                Type = AlertType.CpuHigh,
                Severity = AlertSeverity.Warning,
                Title = "High CPU usage",
                Message = $"CPU usage is {metrics.CpuPercent:0.#}%, above the configured threshold of {mon.CpuThresholdPercent:0.#}%.",
                Hostname = state.Hostname,
                Timestamp = metrics.Timestamp,
                CurrentValue = metrics.CpuPercent,
                Threshold = mon.CpuThresholdPercent,
                Unit = "%",
                DashboardUrl = dashboardOptions.Value.Url,
                Context = ctx
            }, TimeSpan.FromSeconds(alerts.CpuCooldownSeconds), ct).ConfigureAwait(false);
        }

        if (metrics.RamPercent > mon.RamThresholdPercent)
        {
            await TryRaiseAsync(new AlertEvent
            {
                Key = "ram-high",
                Type = AlertType.RamHigh,
                Severity = AlertSeverity.Warning,
                Title = "High RAM usage",
                Message = $"RAM usage is {metrics.RamPercent:0.#}%, above the configured threshold of {mon.RamThresholdPercent:0.#}%.",
                Hostname = state.Hostname,
                Timestamp = metrics.Timestamp,
                CurrentValue = metrics.RamPercent,
                Threshold = mon.RamThresholdPercent,
                Unit = "%",
                DashboardUrl = dashboardOptions.Value.Url,
                Context = ctx
            }, TimeSpan.FromSeconds(alerts.RamCooldownSeconds), ct).ConfigureAwait(false);
        }

        if (metrics.Hardware.GpuLoadPercent is double gpuLoad && gpuLoad > mon.GpuThresholdPercent)
        {
            await TryRaiseAsync(new AlertEvent
            {
                Key = "gpu-high",
                Type = AlertType.GpuHigh,
                Severity = AlertSeverity.Warning,
                Title = "High GPU utilization",
                Message = $"GPU load is {gpuLoad:0.#}%, above {mon.GpuThresholdPercent:0.#}%.",
                Hostname = state.Hostname,
                Timestamp = metrics.Timestamp,
                CurrentValue = gpuLoad,
                Threshold = mon.GpuThresholdPercent,
                Unit = "%",
                DashboardUrl = dashboardOptions.Value.Url,
                Context = ctx
            }, TimeSpan.FromSeconds(alerts.GpuCooldownSeconds), ct).ConfigureAwait(false);
        }

        if (metrics.Hardware.CpuTempC is double cpuTemp && cpuTemp > mon.CpuTempThresholdC)
        {
            await TryRaiseAsync(new AlertEvent
            {
                Key = "cpu-temp-high",
                Type = AlertType.CpuTempHigh,
                Severity = AlertSeverity.Critical,
                Title = "High CPU temperature",
                Message = $"CPU package temperature reached {cpuTemp:0.#}°C (threshold {mon.CpuTempThresholdC:0.#}°C).",
                Hostname = state.Hostname,
                Timestamp = metrics.Timestamp,
                CurrentValue = cpuTemp,
                Threshold = mon.CpuTempThresholdC,
                Unit = "°C",
                DashboardUrl = dashboardOptions.Value.Url,
                Context = ctx
            }, TimeSpan.FromSeconds(alerts.TemperatureCooldownSeconds), ct).ConfigureAwait(false);
        }

        if (metrics.Hardware.GpuTempC is double gpuTemp && gpuTemp > mon.GpuTempThresholdC)
        {
            await TryRaiseAsync(new AlertEvent
            {
                Key = "gpu-temp-high",
                Type = AlertType.GpuTempHigh,
                Severity = AlertSeverity.Critical,
                Title = "High GPU temperature",
                Message = $"GPU core temperature reached {gpuTemp:0.#}°C (threshold {mon.GpuTempThresholdC:0.#}°C).",
                Hostname = state.Hostname,
                Timestamp = metrics.Timestamp,
                CurrentValue = gpuTemp,
                Threshold = mon.GpuTempThresholdC,
                Unit = "°C",
                DashboardUrl = dashboardOptions.Value.Url,
                Context = ctx
            }, TimeSpan.FromSeconds(alerts.TemperatureCooldownSeconds), ct).ConfigureAwait(false);
        }

        foreach (var disk in metrics.Disks)
        {
            if (disk.UsedPercent > mon.DiskThresholdPercent)
            {
                await TryRaiseAsync(new AlertEvent
                {
                    Key = $"disk-low:{disk.Name}",
                    Type = AlertType.DiskSpaceLow,
                    Severity = AlertSeverity.Warning,
                    Title = $"Low disk space ({disk.Name})",
                    Message = $"Drive {disk.Name} ({disk.Label}) is {disk.UsedPercent:0.#}% full ({AlertFormatter.Bytes(disk.FreeBytes)} free).",
                    Hostname = state.Hostname,
                    Timestamp = metrics.Timestamp,
                    CurrentValue = disk.UsedPercent,
                    Threshold = mon.DiskThresholdPercent,
                    Unit = "%",
                    DashboardUrl = dashboardOptions.Value.Url,
                    Context = ctx
                }, TimeSpan.FromSeconds(alerts.DiskCooldownSeconds), ct).ConfigureAwait(false);
            }
        }
    }

    public async Task RaiseDriversStoppedAsync(IReadOnlyList<DriverInfo> stopped, CancellationToken ct)
    {
        if (stopped.Count == 0) return;

        var cooldown = TimeSpan.FromSeconds(alertOptions.CurrentValue.DriverCooldownSeconds);
        var now = timeProvider.GetUtcNow();
        var baseContext = BuildContext(state.GetAlertContext().Metrics);

        if (stopped.Count > monitoringOptions.CurrentValue.MaxDriverAlertsPerScan)
        {
            var context = new Dictionary<string, string>(baseContext)
            {
                ["Stopped drivers"] = string.Join(", ", stopped.Take(25).Select(d => d.Name)) +
                                      (stopped.Count > 25 ? $" (+{stopped.Count - 25} more)" : string.Empty)
            };

            await TryRaiseAsync(new AlertEvent
            {
                Key = "driver-stopped:multiple",
                Type = AlertType.DriversStopped,
                Severity = AlertSeverity.Critical,
                Title = "Multiple Windows drivers stopped",
                Message = $"{stopped.Count} drivers that were running changed to Stopped in the same scan.",
                Hostname = state.Hostname,
                Timestamp = now,
                CurrentValue = stopped.Count,
                DriverName = $"{stopped.Count} drivers",
                DashboardUrl = dashboardOptions.Value.Url,
                Context = context
            }, cooldown, ct).ConfigureAwait(false);
            return;
        }

        foreach (var driver in stopped)
        {
            var context = new Dictionary<string, string>
            {
                ["Display name"] = driver.DisplayName,
                ["Previous state"] = "Running",
                ["Current state"] = driver.State,
                ["Start mode"] = driver.StartMode,
                ["Status"] = driver.Status
            };
            if (!string.IsNullOrEmpty(driver.PathName)) context["Path"] = driver.PathName;
            foreach (var (k, v) in baseContext) context[k] = v;

            await TryRaiseAsync(new AlertEvent
            {
                Key = $"driver-stopped:{driver.Name}",
                Type = AlertType.DriverStopped,
                Severity = AlertSeverity.Critical,
                Title = "Windows driver stopped",
                Message = $"Driver '{driver.Name}' changed from Running to Stopped.",
                Hostname = state.Hostname,
                Timestamp = now,
                DriverName = driver.Name,
                DashboardUrl = dashboardOptions.Value.Url,
                Context = context
            }, cooldown, ct).ConfigureAwait(false);
        }
    }

    public async Task<TestAlertOutcome> SendTestAlertAsync(CancellationToken ct)
    {
        if (!_testCooldown.TryAcquire("test-alert", TestAlertCooldown, out var remaining))
            return new TestAlertOutcome(true, (int)Math.Ceiling(remaining.TotalSeconds), []);

        var alert = new AlertEvent
        {
            Key = "test-alert",
            Type = AlertType.Test,
            Severity = AlertSeverity.Info,
            Title = "Test alert",
            Message = "This is a test alert triggered from the dashboard. No real monitoring state was changed.",
            Hostname = state.Hostname,
            Timestamp = timeProvider.GetUtcNow(),
            DashboardUrl = dashboardOptions.Value.Url,
            IsTest = true,
            Context = BuildContext(state.GetAlertContext().Metrics)
        };

        logger.LogInformation("Test alert requested from the dashboard.");

        await PublishAsync(c => c.Alert(alert)).ConfigureAwait(false);
        var results = await notifications.SendAsync(alert, ct).ConfigureAwait(false);
        await PublishAsync(c => c.AlertDelivery(new AlertDeliveryUpdate(alert.Id, results))).ConfigureAwait(false);

        return new TestAlertOutcome(false, 0, results);
    }

    private async Task<bool> TryRaiseAsync(AlertEvent alert, TimeSpan cooldown, CancellationToken ct)
    {
        if (!_cooldowns.TryAcquire(alert.Key, cooldown))
        {
            logger.LogDebug("Alert {AlertKey} suppressed by cooldown.", alert.Key);
            return false;
        }

        logger.LogWarning("Alert triggered: {AlertKey} - {Message}", alert.Key, alert.Message);
        state.AddAlert(alert);
        await PublishAsync(c => c.Alert(alert)).ConfigureAwait(false);

        if (!_queue.Writer.TryWrite(alert))
            logger.LogError("Alert queue is full; alert {AlertKey} was not sent to notification providers.", alert.Key);

        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Alert dispatcher started.");
        try
        {
            await foreach (var alert in _queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    var results = await notifications.SendAsync(alert, stoppingToken).ConfigureAwait(false);
                    await PublishAsync(c => c.AlertDelivery(new AlertDeliveryUpdate(alert.Id, results))).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Unexpected error while dispatching alert {AlertKey}.", alert.Key);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }

        logger.LogInformation("Alert dispatcher stopped.");
    }

    private async Task PublishAsync(Func<IMonitoringClient, Task> send)
    {
        try
        {
            await send(hub.Clients.All).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "SignalR broadcast failed (transient).");
        }
    }

    private Dictionary<string, string> BuildContext(SystemMetrics? metrics)
    {
        var (latest, running, stopped) = state.GetAlertContext();
        metrics ??= latest;

        var context = new Dictionary<string, string>();
        if (metrics is not null)
        {
            context["CPU usage"] = $"{metrics.CpuPercent:0.#}%";
            if (metrics.Hardware.CpuTempC is double ct) context["CPU temp"] = $"{ct:0.#}°C";
            context["RAM usage"] = $"{metrics.RamPercent:0.#}%";
            context["RAM used / total"] =
                $"{AlertFormatter.Bytes(metrics.UsedMemoryBytes)} / {AlertFormatter.Bytes(metrics.TotalMemoryBytes)}";
            if (metrics.Hardware.GpuLoadPercent is double gl) context["GPU load"] = $"{gl:0.#}%";
            if (metrics.Hardware.GpuTempC is double gt) context["GPU temp"] = $"{gt:0.#}°C";
            context["Network (Down / Up)"] = $"{metrics.Network.DownloadMbps:0.0} / {metrics.Network.UploadMbps:0.0} Mbps";
        }

        context["Drivers running / stopped"] = $"{running} / {stopped}";
        context["System uptime"] = AlertFormatter.Duration(TimeSpan.FromMilliseconds(Environment.TickCount64));
        return context;
    }
}