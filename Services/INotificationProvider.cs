using WindowsResourceMonitor.Models;

namespace WindowsResourceMonitor.Services;

/// <summary>One delivery channel (ntfy, Discord, email...). Throw <see cref="NotificationException"/> on failure.</summary>
public interface INotificationProvider
{
    string Name { get; }
    bool IsEnabled { get; }
    Task SendAsync(AlertEvent alert, CancellationToken ct);
}

/// <summary>Fans an alert out to every enabled provider. Never throws because of a provider failure.</summary>
public interface INotificationService
{
    IReadOnlyList<string> EnabledProviders { get; }
    Task<IReadOnlyList<NotificationResult>> SendAsync(AlertEvent alert, CancellationToken ct);
}
