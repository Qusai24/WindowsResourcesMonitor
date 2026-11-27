# Windows Resource Monitor

A lightweight Windows monitoring service with a local web dashboard for real-time system telemetry, resource monitoring, and alerts.

Monitor CPU, GPU, memory, storage, network activity, temperatures, and Windows drivers from a single dashboard.

## Features

- Real-time CPU, GPU, RAM, storage, and network monitoring
- CPU and GPU temperature monitoring
- Windows driver monitoring
- Live web dashboard
- Configurable resource thresholds
- Alert cooldowns to prevent repeated notifications
- ntfy, Discord, and email notifications
- Live configuration updates
- Windows Service support
- Mobile-friendly dashboard
- Local-first operation

## Dashboard

![Windows Resource Monitor Dashboard](docs/imgs/dashboard.png)

The dashboard provides an overview of current system resources, temperatures, network activity, storage, and driver status.

## Requirements

- Windows 10 or later
- .NET 10

## Getting Started

Clone the repository:

```powershell
git clone https://github.com/Qusai24/WindowsResourcesMonitor.git
cd WindowsResourcesMonitor
```

Restore dependencies:

```powershell
dotnet restore
```

Create your configuration file:

```powershell
Copy-Item appsettings.example.json appsettings.json
```

Run the application:

```powershell
dotnet run -c Release
```

Once running, open the dashboard in your browser.

## Configuration

Application settings are configured through `appsettings.json`.

![Windows Resource Monitor Settings](docs/imgs/settings.png)

Configuration includes:

- Monitoring intervals
- Resource thresholds
- Alert cooldowns
- Notification providers
- Dashboard settings
- Service-related settings

See [Configuration](docs/CONFIGURATION.md) for details.

## Notifications

The monitor can send alerts through:

- ntfy
- Discord
- SMTP email

Notification providers can be enabled and configured independently.

## Running as a Windows Service

For long-running installations, the application can be installed as a Windows Service.

See [Windows Service](docs/WINDOWS-SERVICE.md) for installation, service configuration, and recovery settings.

## Remote Access

The dashboard is intended to run locally by default.

If remote access is required, use an appropriate secure network setup rather than exposing the monitoring service directly to the public internet.

See [Remote Access](docs/REMOTE-ACCESS.md) for more information.

## Architecture

The application is built around separate monitoring, alerting, notification, and web-dashboard components.

For a detailed overview of the application architecture and internal components, see [Architecture](docs/ARCHITECTURE.md).

## Documentation

- [Configuration](docs/CONFIGURATION.md)
- [Windows Service](docs/WINDOWS-SERVICE.md)
- [Notifications](docs/NOTIFICATIONS.md)
- [Remote Access](docs/REMOTE-ACCESS.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Security](docs/SECURITY.md)
- [Troubleshooting](docs/TROUBLESHOOTING.md)

## License

See [LICENSE](LICENSE) for license information.