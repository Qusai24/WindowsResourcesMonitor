# Development

## Technology

The project is a .NET 10 web application configured for Windows Service hosting.

The project targets:

```text
net10.0
```

and publishes for:

```text
win-x64
```

Key dependencies include:

- LibreHardwareMonitorLib
- MailKit
- Microsoft.Extensions.Hosting.WindowsServices
- System.Diagnostics.PerformanceCounter
- System.Management

## Repository layout

```text
WindowsResourcesMonitor/
├── Configuration/
├── Hubs/
├── Models/
├── Properties/
├── Services/
├── wwwroot/
├── Program.cs
├── AssemblyInfo.cs
├── WindowsResourceMonitor.csproj
├── appsettings.example.json
└── README.md
```

## Local development

```powershell
Copy-Item .\appsettings.example.json .\appsettings.json
dotnet restore
dotnet build -c Release
dotnet run -c Release
```

Open:

```text
http://localhost:5000
```

## Secrets

The repository ignores local configuration and secret files, including:

```text
appsettings.json
appsettings.*.json
.env
*.pfx
*.key
```

The sanitized `appsettings.example.json` remains tracked.

## Monitoring loop design

Keep the resource and WMI driver loops independent. WMI can be slower than the normal resource collection cycle.

Monitoring failures should be logged and retried rather than terminating the host when recovery is possible.

## Alert design

When adding an alert:

1. Give it a stable key.
2. Define its condition.
3. Assign severity.
4. Include current value and threshold where appropriate.
5. Apply a cooldown.
6. Keep notification failures isolated.
7. Update dashboard state/events when the UI needs the new alert.

## Notification providers

A provider should:

1. implement the notification abstraction
2. register with dependency injection
3. add configuration and validation
4. isolate external failures
5. avoid logging secrets
6. respect the notification dispatch lifecycle

## Settings changes

`SettingsService` validates supported typed settings, merges JSON sections, writes `appsettings.json`, and broadcasts a fresh snapshot.

Avoid bypassing validation or serializing sensitive configuration into logs.

## Web API changes

For state-changing endpoints preserve:

- `X-Requested-With`
- origin protection
- input validation
- secret redaction
- appropriate HTTP status codes

## Frontend changes

The browser uses SignalR for live state.

When changing the snapshot or event model:

1. update server models
2. update SignalR contracts
3. update browser consumers
4. test a fresh connection
5. test reconnect behavior

## Offline frontend

The current frontend loads SignalR and Chart.js from `cdn.jsdelivr.net`.

A fully offline deployment requires those scripts to be downloaded into `wwwroot` and the script tags and Content Security Policy in `Program.cs` to be updated.

## Publish

```powershell
dotnet publish .\WindowsResourceMonitor.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o .\publish
```

## Release checklist

- Release build succeeds
- dashboard loads
- CPU/RAM metrics update
- charts update
- driver list loads
- alert thresholds work
- cooldowns suppress duplicates
- Test Alert works
- notification provider works
- settings persist
- service starts/stops
- service restarts correctly
- `wwwroot` is included
- no production secrets are packaged
