using WindowsResourceMonitor.Models;

namespace WindowsResourceMonitor.Services;

public sealed class NotificationService(
    IEnumerable<INotificationProvider> providers,
    ILogger<NotificationService> logger) : INotificationService
{
    private static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(60);
    private readonly INotificationProvider[] _providers = providers.ToArray();

    public IReadOnlyList<string> EnabledProviders =>
        _providers.Where(p => p.IsEnabled).Select(p => p.Name).ToArray();

    public async Task<IReadOnlyList<NotificationResult>> SendAsync(AlertEvent alert, CancellationToken ct)
    {
        var enabled = _providers.Where(p => p.IsEnabled).ToArray();
        if (enabled.Length == 0)
        {
            logger.LogWarning("Alert {AlertKey} raised but no notification provider is enabled.", alert.Key);
            return [];
        }

        // Providers run in parallel and are isolated from one another: one failing never blocks the rest.
        return await Task.WhenAll(enabled.Select(p => SendOneAsync(p, alert, ct))).ConfigureAwait(false);
    }

    private async Task<NotificationResult> SendOneAsync(INotificationProvider provider, AlertEvent alert, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ProviderTimeout);

        try
        {
            await provider.SendAsync(alert, timeout.Token).ConfigureAwait(false);
            logger.LogInformation("Notification sent via {Provider} for alert {AlertKey}.", provider.Name, alert.Key);
            return new NotificationResult(provider.Name, true, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // service is shutting down
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Notification via {Provider} timed out for alert {AlertKey}.", provider.Name, alert.Key);
            return new NotificationResult(provider.Name, false, "Timed out.");
        }
        catch (NotificationException ex)
        {
            logger.LogWarning("Notification via {Provider} failed for alert {AlertKey}: {Reason}",
                provider.Name, alert.Key, ex.Message);
            return new NotificationResult(provider.Name, false, ex.Message);
        }
        catch (Exception ex)
        {
            // Only the exception type is logged: unexpected exceptions could embed URLs or credentials.
            logger.LogError("Notification via {Provider} failed unexpectedly for alert {AlertKey} ({ExceptionType}).",
                provider.Name, alert.Key, ex.GetType().Name);
            return new NotificationResult(provider.Name, false, "Unexpected error while sending.");
        }
    }
}
