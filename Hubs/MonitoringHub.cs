using Microsoft.AspNetCore.SignalR;
using WindowsResourceMonitor.Models;
using WindowsResourceMonitor.Services;

namespace WindowsResourceMonitor.Hubs;

/// <summary>Server -> browser messages. Names are the SignalR method names the JavaScript subscribes to.</summary>
public interface IMonitoringClient
{
    Task Snapshot(DashboardSnapshot snapshot);
    Task Metrics(SystemMetrics metrics);
    Task Drivers(DriverUpdate update);
    Task Status(StatusUpdate update);
    Task Alert(AlertEvent alert);
    Task AlertDelivery(AlertDeliveryUpdate update);
    Task Log(LogEntry entry);
}

public sealed class MonitoringHub(DashboardState state, ILogger<MonitoringHub> logger) : Hub<IMonitoringClient>
{
    public override async Task OnConnectedAsync()
    {
        if (!IsSameOriginOrNonBrowser())
        {
            // Blocks other web sites from opening a WebSocket to the local dashboard (cross-site WebSocket hijacking).
            logger.LogWarning("Rejected SignalR connection with an unexpected Origin header.");
            Context.Abort();
            return;
        }

        await Clients.Caller.Snapshot(state.GetSnapshot());
        await base.OnConnectedAsync();
    }

    /// <summary>Lets the browser ask for a full snapshot on demand.</summary>
    public DashboardSnapshot GetSnapshot() => state.GetSnapshot();

    private bool IsSameOriginOrNonBrowser()
    {
        var http = Context.GetHttpContext();
        if (http is null) return false;

        var origin = http.Request.Headers.Origin.ToString();
        if (string.IsNullOrEmpty(origin)) return true; // non-browser clients do not send Origin

        return Uri.TryCreate(origin, UriKind.Absolute, out var originUri) &&
               string.Equals(originUri.Authority, http.Request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }
}


