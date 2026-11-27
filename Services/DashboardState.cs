using Microsoft.Extensions.Options;
using WindowsResourceMonitor.Configuration;
using WindowsResourceMonitor.Models;

namespace WindowsResourceMonitor.Services;

public sealed class DashboardState(IOptionsMonitor<MonitoringOptions> monitoring, TimeProvider timeProvider)
{
    private const int MaxRecentAlerts = 50;
    private const int MaxRecentLogs = 150;

    private readonly object _gate = new();
    private readonly Queue<MetricPoint> _cpuHistory = new();
    private readonly Queue<MetricPoint> _ramHistory = new();
    private readonly Queue<MetricPoint> _gpuHistory = new();
    private readonly List<AlertEvent> _recentAlerts = [];
    private readonly List<LogEntry> _recentLogs = [];

    private SystemMetrics? _metrics;
    private DateTimeOffset? _lastUpdate;
    private DriverUpdate _drivers = new(DateTimeOffset.MinValue, 0, 0, 0, Array.Empty<DriverInfo>());
    private string _status = "Starting";
    private string? _statusDetail;

    public string Hostname { get; } = Environment.MachineName;
    public DateTimeOffset StartedAt { get; } = timeProvider.GetUtcNow();

    public void RecordMetrics(SystemMetrics metrics)
    {
        lock (_gate)
        {
            _metrics = metrics;
            _lastUpdate = metrics.Timestamp;
            Append(_cpuHistory, new MetricPoint(metrics.Timestamp, metrics.CpuPercent));
            Append(_ramHistory, new MetricPoint(metrics.Timestamp, metrics.RamPercent));
            Append(_gpuHistory, new MetricPoint(metrics.Timestamp, metrics.Hardware.GpuLoadPercent ?? 0));
        }
    }

    public DriverUpdate RecordDrivers(IReadOnlyList<DriverInfo> drivers)
    {
        var running = drivers.Count(d => d.State.Equals("Running", StringComparison.OrdinalIgnoreCase));
        var stopped = drivers.Count(d => d.State.Equals("Stopped", StringComparison.OrdinalIgnoreCase));
        var update = new DriverUpdate(timeProvider.GetUtcNow(), drivers.Count, running, stopped, drivers);

        lock (_gate)
        {
            _drivers = update;
        }

        return update;
    }

    public StatusUpdate? SetStatus(string status, string? detail = null)
    {
        lock (_gate)
        {
            if (_status == status && _statusDetail == detail) return null;
            _status = status;
            _statusDetail = detail;
            return new StatusUpdate(status, detail, timeProvider.GetUtcNow());
        }
    }

    public void AddAlert(AlertEvent alert)
    {
        lock (_gate)
        {
            _recentAlerts.Insert(0, alert);
            if (_recentAlerts.Count > MaxRecentAlerts)
                _recentAlerts.RemoveRange(MaxRecentAlerts, _recentAlerts.Count - MaxRecentAlerts);
        }
    }

    public void AddLog(LogEntry entry)
    {
        lock (_gate)
        {
            _recentLogs.Insert(0, entry);
            if (_recentLogs.Count > MaxRecentLogs)
                _recentLogs.RemoveRange(MaxRecentLogs, _recentLogs.Count - MaxRecentLogs);
        }
    }

    public IReadOnlyList<LogEntry> GetLogs(string? level = null, int limit = 100)
    {
        lock (_gate)
        {
            IEnumerable<LogEntry> query = _recentLogs;
            if (!string.IsNullOrWhiteSpace(level) && !level.Equals("all", StringComparison.OrdinalIgnoreCase))
                query = query.Where(l => l.Level.Equals(level, StringComparison.OrdinalIgnoreCase));
            return query.Take(Math.Clamp(limit, 1, MaxRecentLogs)).ToArray();
        }
    }

    public (SystemMetrics? Metrics, int RunningDrivers, int StoppedDrivers) GetAlertContext()
    {
        lock (_gate)
        {
            return (_metrics, _drivers.Running, _drivers.Stopped);
        }
    }

    public DashboardSnapshot GetSnapshot()
    {
        var opts = monitoring.CurrentValue;
        lock (_gate)
        {
            return new DashboardSnapshot(
                Hostname,
                StartedAt,
                _status,
                _statusDetail,
                _lastUpdate,
                _metrics,
                _cpuHistory.ToArray(),
                _ramHistory.ToArray(),
                _gpuHistory.ToArray(),
                _drivers,
                _recentAlerts.ToArray(),
                _recentLogs.ToArray(),
                opts.CpuThresholdPercent,
                opts.RamThresholdPercent,
                opts.GpuThresholdPercent,
                opts.CpuTempThresholdC,
                opts.GpuTempThresholdC,
                opts.DiskThresholdPercent,
                opts.HistorySize);
        }
    }

    private void Append(Queue<MetricPoint> queue, MetricPoint point)
    {
        var max = monitoring.CurrentValue.HistorySize;
        queue.Enqueue(point);
        while (queue.Count > max)
            queue.Dequeue();
    }
}