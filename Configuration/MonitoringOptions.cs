using System.ComponentModel.DataAnnotations;

namespace WindowsResourceMonitor.Configuration;

public sealed class MonitoringOptions
{
    public const string SectionName = "Monitoring";

    [Range(1, 3600)]
    public int PollIntervalSeconds { get; set; } = 2;

    [Range(1.0, 100.0)]
    public double CpuThresholdPercent { get; set; } = 90;

    [Range(1.0, 100.0)]
    public double RamThresholdPercent { get; set; } = 90;

    [Range(1.0, 100.0)]
    public double GpuThresholdPercent { get; set; } = 95;

    [Range(30.0, 120.0)]
    public double CpuTempThresholdC { get; set; } = 85;

    [Range(30.0, 120.0)]
    public double GpuTempThresholdC { get; set; } = 85;

    [Range(50.0, 99.5)]
    public double DiskThresholdPercent { get; set; } = 90;

    public bool EnableHardwareSensors { get; set; } = true;

    [Range(5, 3600)]
    public int DriverPollIntervalSeconds { get; set; } = 10;

    /// <summary>Number of samples kept for the dashboard charts.</summary>
    [Range(10, 1000)]
    public int HistorySize { get; set; } = 120;

    /// <summary>
    /// If more drivers than this stop in a single scan, one grouped alert is sent
    /// instead of one alert per driver (protects against notification storms).
    /// </summary>
    [Range(1, 100)]
    public int MaxDriverAlertsPerScan { get; set; } = 5;
}