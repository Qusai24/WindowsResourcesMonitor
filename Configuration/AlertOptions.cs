using System.ComponentModel.DataAnnotations;

namespace WindowsResourceMonitor.Configuration;

public sealed class AlertOptions
{
    public const string SectionName = "Alerts";

    [Range(0, 604800)]
    public int CpuCooldownSeconds { get; set; } = 300;

    [Range(0, 604800)]
    public int RamCooldownSeconds { get; set; } = 300;

    [Range(0, 604800)]
    public int GpuCooldownSeconds { get; set; } = 300;

    [Range(0, 604800)]
    public int TemperatureCooldownSeconds { get; set; } = 300;

    [Range(0, 604800)]
    public int DiskCooldownSeconds { get; set; } = 3600;

    [Range(0, 604800)]
    public int DriverCooldownSeconds { get; set; } = 300;
}