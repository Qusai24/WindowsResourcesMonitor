import os

docs_dir = "docs"
os.makedirs(docs_dir, exist_ok=True)

docs = {
    "configuration.md": """# Configuration

Windows Resource Monitor binds `appsettings.json` to strongly typed options (`MonitoringOptions`, `AlertOptions`, `NtfyOptions`, `DiscordOptions`, `EmailOptions`, and `DashboardOptions`) and validates them at startup.

## Initial Setup
1. Copy `appsettings.example.json` to `appsettings.json` in the application directory.
2. Adjust thresholds, polling rates, and notification providers either through the web dashboard **Settings** modal or by editing `appsettings.json` directly.

## Live Hot-Reload vs. Restart Required
* **Live Hot-Reload (`IOptionsMonitor<T>`):** Changes to `Monitoring`, `Alerts`, `Ntfy`, `Discord`, and `Email` apply immediately without restarting the Windows Service. Saving from the web dashboard writes directly to `appsettings.json` and broadcasts an updated snapshot over SignalR.
* **Restart Required:** Changes to `Dashboard:Url`, `Dashboard:AllowNonLoopback`, or `AllowedHosts` require `Restart-Service WindowsResourceMonitor`.

## Configuration Reference

### `Monitoring`
| Key | Default | Description |
| :--- | :---: | :--- |
| `PollIntervalSeconds` | `1` | Interval (in seconds) between CPU, RAM, GPU, disk, and network samples. |
| `DriverPollIntervalSeconds` | `10` | Interval (in seconds) between `Win32_SystemDriver` WMI scans. |
| `CpuThresholdPercent` | `90` | Triggers `cpu-high` alert when exceeded. |
| `RamThresholdPercent` | `90` | Triggers `ram-high` alert when exceeded. |
| `GpuThresholdPercent` | `95` | Triggers `gpu-high` alert when exceeded. |
| `CpuTempThresholdC` | `85` | Triggers `cpu-temp-high` critical alert (°C). |
| `GpuTempThresholdC` | `85` | Triggers `gpu-temp-high` critical alert (°C). |
| `DiskThresholdPercent` | `90` | Triggers `disk-low` alert per volume when used space exceeds threshold. |
| `EnableHardwareSensors` | `true` | Enables LibreHardwareMonitor sensors (temps, wattage, VRAM, fan RPMs). |
| `HistorySize` | `120` | Number of rolling data points retained per chart in memory. |
| `MaxDriverAlertsPerScan` | `5` | Groups driver alerts into a single burst alert if more than this many stop in one scan. |

### `Alerts` (Cooldowns in Seconds)
| Key | Default | Description |
| :--- | :---: | :--- |
| `CpuCooldownSeconds` | `300` | Minimum wait between repeated CPU alerts. |
| `RamCooldownSeconds` | `300` | Minimum wait between repeated RAM alerts. |
| `GpuCooldownSeconds` | `300` | Minimum wait between repeated GPU alerts. |
| `TemperatureCooldownSeconds` | `300` | Minimum wait between CPU/GPU temperature alerts. |
| `DiskCooldownSeconds` | `3600` | Minimum wait between low disk space alerts per drive. |
| `DriverCooldownSeconds` | `300` | Minimum wait between stopped driver alerts. |

### Environment Variable Overrides
Any setting in `appsettings.json` can be overridden with machine-level environment variables using `__` as the section separator:
```powershell
[Environment]::SetEnvironmentVariable("Discord__WebhookUrl", "[https://discord.com/api/webhooks/](https://discord.com/api/webhooks/)...", "Machine")
[Environment]::SetEnvironmentVariable("Email__Password", "your-app-password", "Machine")
Restart-Service WindowsResourceMonitor