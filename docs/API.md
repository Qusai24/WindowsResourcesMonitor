# HTTP API and SignalR

This document describes the server endpoints currently defined by the application.

## Base URL

Default:

```text
http://127.0.0.1:5000
```

Controlled by `Dashboard:Url`.

## `GET /api/health`

Returns health information including status, detail, hostname, startup time, last update, and uptime.

If the current status is `Degraded`, the endpoint returns HTTP `503`.

## `GET /api/snapshot`

Returns the current dashboard snapshot.

## `GET /api/metrics`

Returns the latest collected metrics.

Before the first successful collection, it returns HTTP `503`:

```json
{
  "message": "Metrics not yet collected."
}
```

## `POST /api/settings`

Updates supported telemetry, alert, and notification configuration.

The request requires:

```text
X-Requested-With: dashboard
```

The server validates the typed monitoring and alert settings, updates `appsettings.json`, and broadcasts a fresh snapshot.

## `POST /api/alerts/test`

Dispatches a test notification through enabled providers.

The request requires:

```text
X-Requested-With: dashboard
```

The test action is separately throttled for 10 seconds.

## SignalR

Hub:

```text
/hubs/monitoring
```

The dashboard uses SignalR for live updates.

Current event categories include:

- metrics
- drivers
- status
- alert
- alertDelivery
- snapshot

## Client lifecycle

```text
GET /api/snapshot
        |
        v
connect /hubs/monitoring
        |
        v
receive live metrics / drivers / alerts / status
```

## Security

State-changing endpoints require the dashboard request header. The SignalR hub also enforces same-origin WebSocket handshakes.

These controls do not provide user authentication.

If using a reverse proxy or Tailscale Serve, ensure WebSocket/SignalR traffic is supported and the hostname is included in `AllowedHosts`.
