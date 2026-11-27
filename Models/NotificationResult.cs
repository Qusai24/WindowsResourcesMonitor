namespace WindowsResourceMonitor.Models;

/// <summary>Outcome of one provider delivering one alert. <see cref="Error"/> never contains secrets.</summary>
public sealed record NotificationResult(string Provider, bool Success, string? Error);

public sealed record TestAlertResponse(bool Success, string Message, IReadOnlyList<NotificationResult> Results);
