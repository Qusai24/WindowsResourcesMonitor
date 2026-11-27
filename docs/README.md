# Windows Resource Monitor Documentation

This directory contains the detailed documentation for Windows Resource Monitor.

## Documentation map

| Document | Purpose |
|---|---|
| [Configuration](CONFIGURATION.md) | Application settings, defaults, validation, and environment overrides |
| [Notifications](NOTIFICATIONS.md) | ntfy, Discord, SMTP, test alerts, secrets, and delivery behavior |
| [Windows Service](WINDOWS-SERVICE.md) | Publishing, installing, starting, stopping, recovery, and updating |
| [Remote Access](REMOTE-ACCESS.md) | Local-only operation, Tailscale Serve, mobile access, and `AllowedHosts` |
| [Architecture](ARCHITECTURE.md) | Runtime components, monitoring loops, SignalR, alerts, and data flow |
| [API](API.md) | HTTP endpoints and SignalR hub behavior |
| [Monitoring](MONITORING.md) | Telemetry, driver detection, thresholds, cooldowns, and dashboard behavior |
| [Security](SECURITY.md) | Network exposure, secrets, headers, service identity, and hardening |
| [Troubleshooting](TROUBLESHOOTING.md) | Common startup, telemetry, dashboard, driver, notification, and service problems |
| [Development](DEVELOPMENT.md) | Project structure, local development, build/publish workflow, and implementation notes |

## Images

- `imgs/dashboard.png` — main monitoring dashboard
- `imgs/settings.png` — telemetry and alert configuration modal

The root `README.md` is intentionally concise. These documents contain the operational and developer-level details that do not belong on the project landing page.
