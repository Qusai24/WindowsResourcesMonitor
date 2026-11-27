namespace WindowsResourceMonitor.Models;

public enum AlertType
{
    CpuHigh,
    RamHigh,
    GpuHigh,
    CpuTempHigh,
    GpuTempHigh,
    DiskSpaceLow,
    DriverStopped,
    DriversStopped,
    Test
}

public enum AlertSeverity
{
    Info,
    Warning,
    Critical
}

public sealed record AlertEvent
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Key { get; init; }
    public required AlertType Type { get; init; }
    public required AlertSeverity Severity { get; init; }
    public required string Title { get; init; }
    public required string Message { get; init; }
    public required string Hostname { get; init; }
    public required DateTimeOffset Timestamp { get; init; }
    public double? CurrentValue { get; init; }
    public double? Threshold { get; init; }
    public string? Unit { get; init; }
    public string? DriverName { get; init; }
    public string? DashboardUrl { get; init; }
    public bool IsTest { get; init; }
    public IReadOnlyDictionary<string, string> Context { get; init; } = new Dictionary<string, string>();
}