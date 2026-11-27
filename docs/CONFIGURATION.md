# Configuration

Windows Resource Monitor uses `appsettings.json` for runtime configuration. The repository includes `appsettings.example.json` as the sanitized template.

Configuration is strongly typed and validated when the application starts. Invalid configuration prevents normal startup and is reported through the console and Windows Event Log.

## Initial setup

```powershell
Copy-Item .\appsettings.example.json .\appsettings.json
```

`appsettings.json` is ignored by Git, so credentials and machine-specific values are not committed.

## `Monitoring`

| Setting | Default | Valid range / meaning |
|---|---:|---|
| `PollIntervalSeconds` | `2` | `1`–`3600`; resource polling interval |
| `CpuThresholdPercent` | `90` | `1`–`100`; CPU alert threshold |
| `RamThresholdPercent` | `90` | `1`–`100`; RAM alert threshold |
| `GpuThresholdPercent` | `95` | `1`–`100`; GPU alert threshold |
| `CpuTempThresholdC` | `85` | `30`–`120`; CPU temperature threshold |
| `GpuTempThresholdC` | `85` | `30`–`120`; GPU temperature threshold |
| `DiskThresholdPercent` | `90` | `50`–`99.5`; disk-capacity threshold |
| `EnableHardwareSensors` | `true` | Enables hardware sensors |
| `DriverPollIntervalSeconds` | `10` | `5`–`3600`; Windows driver scan interval |
| `HistorySize` | `120` | `10`–`1000`; chart samples retained |
| `MaxDriverAlertsPerScan` | `5` | `1`–`100`; driver alert fan-out limit |

## `Alerts`

| Setting | Default |
|---|---:|
| `CpuCooldownSeconds` | `300` |
| `RamCooldownSeconds` | `300` |
| `GpuCooldownSeconds` | `300` |
| `TemperatureCooldownSeconds` | `300` |
| `DiskCooldownSeconds` | `3600` |
| `DriverCooldownSeconds` | `300` |

Cooldown values accept `0` through `604800` seconds.

## `Ntfy`

```json
"Ntfy": {
  "Enabled": false,
  "BaseUrl": "https://ntfy.sh",
  "Topic": "",
  "Token": ""
}
```

`Token` is optional and should preferably be supplied through the environment.

## `Discord`

```json
"Discord": {
  "Enabled": false,
  "WebhookUrl": ""
}
```

Prefer `Discord__WebhookUrl` as an environment variable for the secret.

## `Email`

```json
"Email": {
  "Enabled": false,
  "Host": "smtp.example.com",
  "Port": 587,
  "UseStartTls": true,
  "UseSslOnConnect": false,
  "Username": "",
  "Password": "",
  "From": "",
  "Recipients": [ "" ]
}
```

TLS is mandatory. The validator rejects plaintext SMTP.

## `Dashboard`

```json
"Dashboard": {
  "Url": "http://127.0.0.1:5000",
  "AllowNonLoopback": false
}
```

The default is loopback-only. The dashboard has no built-in authentication, so enabling non-loopback access requires an appropriate external access-control strategy.

## `AllowedHosts`

Default:

```json
"AllowedHosts": "localhost;127.0.0.1;[::1]"
```

For Tailscale access, add the machine's `.ts.net` hostname.

## `Logging`

The example configuration uses `Information` for application logs and `Warning` for ASP.NET Core logs, including the Windows Event Log provider.

## Environment variables

.NET configuration uses `__` for nested sections:

```powershell
[Environment]::SetEnvironmentVariable("Email__Password", "your-secret", "Machine")
[Environment]::SetEnvironmentVariable("Ntfy__Token", "tk_xxx", "Machine")
[Environment]::SetEnvironmentVariable("Discord__WebhookUrl", "https://discord.com/api/webhooks/...", "Machine")
Restart-Service WindowsResourceMonitor
```

Environment variables are especially useful for notification secrets.

## Live settings

The dashboard Settings modal can update telemetry, alert, and notification configuration. The service validates supported settings, writes the updated JSON, and broadcasts a fresh SignalR snapshot.

![Settings](imgs/settings.png)

## Recommended workflow

1. Copy `appsettings.example.json`.
2. Keep the dashboard loopback-only unless remote access is deliberate.
3. Set thresholds and polling intervals.
4. Configure only the notification providers you need.
5. Prefer environment variables for secrets.
6. Start the application.
7. Use **Test Alert** to verify notification delivery.
