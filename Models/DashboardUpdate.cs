namespace WindowsResourceMonitor.Models;

public sealed record MetricPoint(DateTimeOffset Timestamp, double Value);

public sealed record DriverUpdate(
    DateTimeOffset Timestamp,
    int Total,
    int Running,
    int Stopped,
    IReadOnlyList<DriverInfo> Drivers);

public sealed record StatusUpdate(string Status, string? Detail, DateTimeOffset Timestamp);

public sealed record AlertDeliveryUpdate(Guid AlertId, IReadOnlyList<NotificationResult> Results);

public sealed record LogEntry(
    DateTimeOffset Timestamp,
    string Level,
    string Category,
    string Message);

/// <summary>Everything a freshly connected dashboard needs. Contains no secrets.</summary>
public sealed record DashboardSnapshot(
    string Hostname,
    DateTimeOffset StartedAt,
    string Status,
    string? StatusDetail,
    DateTimeOffset? LastUpdate,
    SystemMetrics? Metrics,
    IReadOnlyList<MetricPoint> CpuHistory,
    IReadOnlyList<MetricPoint> RamHistory,
    IReadOnlyList<MetricPoint> GpuHistory,
    DriverUpdate Drivers,
    IReadOnlyList<AlertEvent> RecentAlerts,
    IReadOnlyList<LogEntry> RecentLogs,
    double CpuThresholdPercent,
    double RamThresholdPercent,
    double GpuThresholdPercent,
    double CpuTempThresholdC,
    double GpuTempThresholdC,
    double DiskThresholdPercent,
    int HistorySize);