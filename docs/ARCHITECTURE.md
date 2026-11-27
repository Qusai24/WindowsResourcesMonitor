# Architecture

Windows Resource Monitor is a .NET 10 web application hosted as a Windows Service.

## High-level flow

```text
                    +-----------------------------+
                    |     MonitoringWorker        |
                    |-----------------------------|
                    | Resource loop               |
                    | Driver loop                 |
                    +------+-------------+--------+
                           |             |
                           v             v
                 IResourceMonitor   IDriverMonitor
                           |             |
                           +------+------+ 
                                  |
                                  v
                           DashboardState
                                  |
                   +--------------+--------------+
                   |                             |
                   v                             v
             SignalR Hub                    AlertService
                   |                             |
                   v                             v
              Browser UI                 AlertEvent queue
                                                 |
                                                 v
                                        NotificationService
                                           /       |       \
                                        ntfy    Discord    Email
```

## Startup

`Program.cs`:

1. Detects Windows Service execution.
2. Sets the service content root.
3. Enables Windows Service hosting.
4. Binds and validates typed configuration.
5. Registers SignalR.
6. Registers outbound HTTP clients.
7. Registers monitoring, driver, alert, notification, state, and logging services.
8. Configures HTTP security headers and static files.
9. Maps the SignalR hub and REST endpoints.

## MonitoringWorker

`MonitoringWorker` is a hosted background service with two independent loops.

### Resource loop

The resource loop initializes the resource monitor, collects telemetry, updates `DashboardState`, publishes metrics over SignalR, evaluates alerts, and refreshes service status.

### Driver loop

The driver loop queries WMI, records driver transitions, updates dashboard state, raises alerts for newly stopped armed drivers, and refreshes service status.

The loops remain independent so slow WMI queries do not delay the resource cycle.

## DriverMonitor

The driver monitor queries `Win32_SystemDriver` from `root\cimv2` and tracks:

- name
- display name
- state
- start mode
- status
- path

A driver is armed after being observed as `Running`. A later `Stopped` state generates an alert and disarms it. Returning to `Running` re-arms it.

## DashboardState

Shared in-memory state supplies the current snapshot used by REST endpoints, SignalR, charts, drivers, alerts, and service logs.

## SignalR

The live hub is:

```text
/hubs/monitoring
```

It provides live metrics, driver, status, alert, alert-delivery, and snapshot events.

A new client can receive a current snapshot immediately after connecting.

## AlertService

`AlertService` evaluates threshold conditions for CPU, RAM, GPU, temperatures, disk capacity, and driver stop events.

It uses cooldown tracking and a bounded `Channel<AlertEvent>`.

The queue is bounded to 100 events and uses a single reader. This keeps slow notification delivery away from the telemetry polling loop.

## NotificationService

Notification providers are registered behind a common abstraction:

- ntfy
- Discord
- email

Outbound HTTP clients use a 15-second timeout.

Provider failures are isolated from monitoring.

## SettingsService

The settings flow is:

```text
Browser
  |
  | POST /api/settings
  v
SettingsService
  |
  +-- validate
  +-- merge sections
  +-- write appsettings.json
  |
  v
IOptionsMonitor<T>
  |
  v
live configuration
```

Settings writes are serialized with a file lock and a fresh dashboard snapshot is broadcast after a successful update.

## Web UI

The browser UI lives in `wwwroot` and uses HTML/CSS/JavaScript, SignalR, and Chart.js.

The browser loads SignalR and Chart.js from `cdn.jsdelivr.net` in the current project.

## Failure isolation

- Resource collection errors are caught by the resource loop.
- WMI errors are caught by the driver loop.
- Notification failures are isolated.
- Slow driver queries do not block resource polling.
- Configuration is validated on startup.
- The dashboard can show `Degraded` without the host necessarily terminating.
