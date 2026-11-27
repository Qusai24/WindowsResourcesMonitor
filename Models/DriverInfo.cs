namespace WindowsResourceMonitor.Models;

public sealed record DriverInfo(
    string Name,
    string DisplayName,
    string State,
    string StartMode,
    string Status,
    string? PathName);
