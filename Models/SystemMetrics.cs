namespace WindowsResourceMonitor.Models;

public sealed record DiskDriveMetric(
    string Name,
    string Label,
    long TotalBytes,
    long FreeBytes,
    long UsedBytes,
    double UsedPercent);

public sealed record NetworkMetrics(
    double DownloadMbps,
    double UploadMbps,
    long TotalBytesReceived,
    long TotalBytesSent);

public sealed record ProcessMetric(
    int Pid,
    string Name,
    double CpuPercent,
    long MemoryBytes);

public sealed record FanReading(
    string Name,
    double Rpm);

public sealed record HardwareMetrics(
    bool Available,
    string? CpuName,
    double? CpuTempC,
    double? CpuPowerW,
    string? GpuName,
    double? GpuLoadPercent,
    double? GpuTempC,
    double? GpuVramUsedMb,
    double? GpuVramTotalMb,
    IReadOnlyList<FanReading> Fans);

public sealed record SystemMetrics(
    DateTimeOffset Timestamp,
    double CpuPercent,
    long TotalMemoryBytes,
    long AvailableMemoryBytes,
    long UsedMemoryBytes,
    double RamPercent,
    long UptimeSeconds,
    NetworkMetrics Network,
    IReadOnlyList<DiskDriveMetric> Disks,
    IReadOnlyList<ProcessMetric> TopProcesses,
    HardwareMetrics Hardware);