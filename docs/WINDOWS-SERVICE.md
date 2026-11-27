# Windows Service

Windows Resource Monitor can run as a native Windows Service through the .NET Windows Services hosting integration.

## Requirements

- Windows 10/11 or Windows Server 2016+ x64
- .NET 10 SDK for building

## Build

```powershell
dotnet restore
dotnet build -c Release
```

## Publish

```powershell
dotnet publish .\WindowsResourceMonitor.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o .\publish
```

The project is configured for self-contained Windows x64 single-file publishing.

## Deploy

```powershell
New-Item -ItemType Directory C:\Services\WindowsResourceMonitor -Force
Copy-Item .\publish\* C:\Services\WindowsResourceMonitor\ -Recurse -Force
```

The service directory must contain the executable, production `appsettings.json`, and `wwwroot\`.

## Register

Open **Administrator PowerShell**. Use `sc.exe`, not `sc`.

```powershell
sc.exe create WindowsResourceMonitor `
  binPath= "C:\Services\WindowsResourceMonitor\WindowsResourceMonitor.exe" `
  start= auto `
  DisplayName= "Windows Resource Monitor"

sc.exe description WindowsResourceMonitor `
  "Monitors system hardware telemetry and Windows drivers; hosts a live SignalR dashboard; dispatches multi-channel alerts."

sc.exe failure WindowsResourceMonitor `
  reset= 86400 `
  actions= restart/5000/restart/5000/restart/30000
```

## Service commands

```powershell
sc.exe start WindowsResourceMonitor
sc.exe query WindowsResourceMonitor
sc.exe stop WindowsResourceMonitor
sc.exe delete WindowsResourceMonitor
```

The service runs as `LocalSystem` by default.

## Updating

1. Stop the service.
2. Replace the published files.
3. Preserve production `appsettings.json`.
4. Confirm `wwwroot\` exists.
5. Start the service.
6. Check the dashboard and Event Log.

```powershell
sc.exe stop WindowsResourceMonitor
Copy-Item .\publish\* C:\Services\WindowsResourceMonitor\ -Recurse -Force
sc.exe start WindowsResourceMonitor
```

## Service startup failures

Check:

```powershell
sc.exe query WindowsResourceMonitor
```

Then inspect the Windows Application Event Log for configuration validation errors.

The application validates its strongly typed configuration on startup.

## Content root

When running as a Windows Service, the application uses its executable directory as the content root. `appsettings.json` and `wwwroot` are therefore expected beside the executable.

## Security

`LocalSystem` is a highly privileged account. Protect the service directory and executable from unauthorized modification.

If changing the service account, verify access to WMI, performance counters, hardware monitoring components, and the application directory.
