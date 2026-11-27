using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using WindowsResourceMonitor.Configuration;
using WindowsResourceMonitor.Hubs;

namespace WindowsResourceMonitor.Services;

/// <summary>
/// Runs two independent loops: CPU/RAM (every PollIntervalSeconds) and drivers (every DriverPollIntervalSeconds).
/// They are separate so a slow WMI query can never delay the 2-second metrics cycle.
/// Each cycle has its own try/catch: monitoring failures are logged and retried on the next tick.
/// Notification failures are isolated inside <see cref="INotificationService"/> and never reach this class.
/// </summary>
public sealed class MonitoringWorker(
    IResourceMonitor resources,
    IDriverMonitor drivers,
    IAlertService alerts,
    DashboardState state,
    IHubContext<MonitoringHub, IMonitoringClient> hub,
    IOptionsMonitor<MonitoringOptions> options,
    ILogger<MonitoringWorker> logger) : BackgroundService
{
    private int _resourcesFailing; // 0/1
    private int _driversFailing;   // 0/1

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.CurrentValue;
        logger.LogInformation(
            "Monitoring worker starting (metrics every {Metrics}s, drivers every {Drivers}s).",
            o.PollIntervalSeconds, o.DriverPollIntervalSeconds);

        try
        {
            await Task.WhenAll(RunResourceLoopAsync(stoppingToken), RunDriverLoopAsync(stoppingToken))
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // normal shutdown
        }

        logger.LogInformation("Monitoring worker stopped.");
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("Monitoring worker stopping.");
        state.SetStatus("Stopping");
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
    }

    // ------------------------------------------------------------ CPU / RAM

    private async Task RunResourceLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.CurrentValue.PollIntervalSeconds));
        var consecutiveFailures = 0;

        do
        {
            try
            {
                if (!resources.IsInitialized)
                {
                    resources.Initialize();
                    // PerformanceCounter needs two samples a little apart before it returns a real value.
                    await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                }

                var metrics = resources.Collect();
                state.RecordMetrics(metrics);
                await PublishAsync(c => c.Metrics(metrics)).ConfigureAwait(false);
                logger.LogDebug("CPU {Cpu}% RAM {Ram}%", metrics.CpuPercent, metrics.RamPercent);

                await alerts.EvaluateMetricsAsync(metrics, ct).ConfigureAwait(false);

                if (consecutiveFailures > 0)
                {
                    logger.LogInformation("Resource metric collection recovered after {Count} failed cycle(s).", consecutiveFailures);
                    consecutiveFailures = 0;
                }

                Interlocked.Exchange(ref _resourcesFailing, 0);
                await RefreshStatusAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                consecutiveFailures++;
                LogFailure("CPU/RAM metric collection", consecutiveFailures, ex);
                resources.Reset(); // force re-initialisation on the next cycle
                Interlocked.Exchange(ref _resourcesFailing, 1);
                await RefreshStatusAsync().ConfigureAwait(false);
            }
        }
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
    }

    // ------------------------------------------------------------ drivers

    private async Task RunDriverLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.CurrentValue.DriverPollIntervalSeconds));
        var consecutiveFailures = 0;

        do
        {
            try
            {
                var result = await drivers.ScanAsync(ct).ConfigureAwait(false);

                if (result.IsBaseline)
                {
                    logger.LogInformation("Driver baseline established: {Total} drivers.", result.Drivers.Count);
                }

                foreach (var t in result.Transitions)
                {
                    logger.LogInformation("Driver {Driver} changed state: {Old} -> {New}", t.Name, t.OldState, t.NewState);
                }

                var update = state.RecordDrivers(result.Drivers);
                await PublishAsync(c => c.Drivers(update)).ConfigureAwait(false);

                if (result.NewlyStopped.Count > 0)
                    await alerts.RaiseDriversStoppedAsync(result.NewlyStopped, ct).ConfigureAwait(false);

                if (consecutiveFailures > 0)
                {
                    logger.LogInformation("Driver scanning recovered after {Count} failed cycle(s).", consecutiveFailures);
                    consecutiveFailures = 0;
                }

                Interlocked.Exchange(ref _driversFailing, 0);
                await RefreshStatusAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                consecutiveFailures++;
                LogFailure("WMI driver scan", consecutiveFailures, ex);
                Interlocked.Exchange(ref _driversFailing, 1);
                await RefreshStatusAsync().ConfigureAwait(false);
            }
        }
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
    }

    // ------------------------------------------------------------ helpers

    /// <summary>Logs the first failure and then once per 30 consecutive failures to avoid log spam.</summary>
    private void LogFailure(string what, int consecutive, Exception ex)
    {
        if (consecutive == 1 || consecutive % 30 == 0)
            logger.LogError(ex, "{Operation} failed ({Consecutive} consecutive failure(s)); will retry.", what, consecutive);
        else
            logger.LogDebug(ex, "{Operation} still failing ({Consecutive}).", what, consecutive);
    }

    private async Task RefreshStatusAsync()
    {
        var resourcesFailing = Volatile.Read(ref _resourcesFailing) == 1;
        var driversFailing = Volatile.Read(ref _driversFailing) == 1;

        var update = (resourcesFailing, driversFailing) switch
        {
            (false, false) => state.SetStatus("Running"),
            (true, false) => state.SetStatus("Degraded", "CPU/RAM collection is failing; retrying."),
            (false, true) => state.SetStatus("Degraded", "WMI driver scan is failing; retrying."),
            _ => state.SetStatus("Degraded", "CPU/RAM collection and WMI driver scan are failing; retrying.")
        };

        if (update is not null)
            await PublishAsync(c => c.Status(update)).ConfigureAwait(false);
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
}
