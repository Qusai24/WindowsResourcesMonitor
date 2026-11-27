# Windows Resource Monitor

A self-contained **.NET 10 Windows Service** that polls system telemetry (CPU, GPU, RAM, temperatures, disk usage, network throughput, and top processes), watches Windows kernel drivers via WMI, hosts a live **Onyx & Gold** SignalR dashboard on `http://localhost:5000`, and sends multi-channel alerts through **ntfy.sh**, **Discord**, and **SMTP Email**.

## 1. Prerequisites & Configuration
* **OS:** Windows 10/11 or Windows Server 2016+ (x64).
* **SDK (for building):** **.NET 10 SDK** (`dotnet --version` prints `10.0.x`). The published executable is self-contained and requires no runtime on the target machine.
* **Frontend Scripts:** The browser loads SignalR and Chart.js from `cdn.jsdelivr.net`. To run fully offline, download both scripts into `wwwroot/` and update the `<script src>` tags and `Content-Security-Policy` header in `Program.cs`.

### Initial Setup
```powershell
cd WindowsResourceMonitor
Copy-Item .\appsettings.example.json .\appsettings.json
dotnet restore
dotnet build -c Release
```
Edit `appsettings.json` before starting (all options are bound to strongly typed configuration classes and validated on startup; invalid settings fail fast with a clear message in the console and Windows Event Log).

### Managing Secrets Safely
`appsettings.json` is excluded in `.gitignore`. Any setting can also be overridden with machine-wide environment variables using `__` as the section separator:
```powershell
[Environment]::SetEnvironmentVariable("Email__Password",     "abcd efgh ijkl mnop", "Machine")
[Environment]::SetEnvironmentVariable("Ntfy__Token",         "tk_xxx",              "Machine")
[Environment]::SetEnvironmentVariable("Discord__WebhookUrl", "https://discord.com/api/webhooks/...", "Machine")
Restart-Service WindowsResourceMonitor
```

## 2. Notification Channels
You can configure these channels either directly in `appsettings.json` or live through the dashboard's **Settings -> Alert Channels** modal:

### ntfy.sh (Mobile Push)
1. Pick a long, unguessable topic (e.g., `wrm-8f3k2j9x-prod`), as public topics on `ntfy.sh` are not private.
2. Subscribe to that topic in the **ntfy** app on your phone.
3. Configure `"Ntfy"`: `{ "Enabled": true, "BaseUrl": "https://ntfy.sh", "Topic": "wrm-8f3k2j9x-prod" }` (add `Token` only for protected or self-hosted servers).

### Discord Webhook
Open **Server Settings -> Integrations -> Webhooks -> New Webhook**, copy the URL, set `"Discord": { "Enabled": true }`, and provide `WebhookUrl` (validated against `https://discord.com/api/webhooks/...`).

### SMTP Email (Gmail App Password)
1. Enable **2-Step Verification** on your Google account and generate a 16-character App Password at `https://myaccount.google.com/apppasswords`.
2. Configure `"Email"`:
```json
"Email": {
  "Enabled": true,
  "Host": "smtp.gmail.com",
  "Port": 587,
  "UseStartTls": true,
  "Username": "you@example.com",
  "Password": "",
  "From": "you@example.com",
  "Recipients": [ "you@example.com" ]
}
```
TLS is mandatory; the startup validator rejects plaintext SMTP.

## 3. Running & Live Hot-Reload Configuration
Run in console mode to verify locally:
```powershell
dotnet run -c Release
```
Open `http://localhost:5000` in your browser. Within ~1–3 seconds, telemetry cards populate, live charts begin scrolling, and the status pill switches to **Live**.

* **Live Web Settings Modal:** Click **Settings** in the top-right header to adjust CPU/RAM/GPU/Temperature/Disk alert thresholds, polling intervals, chart history size, alert cooldowns, and notification channel toggles/credentials. Changes write directly to `appsettings.json` and hot-reload live via `IOptionsMonitor<T>` without restarting the service.
* **Test Alerts:** Click **Test Alert** to dispatch a `[TEST]` notification across all enabled providers simultaneously (subject to a 10-second throttle; bypasses real alert cooldowns).

## 4. Publishing & Installing as a Windows Service
Publish as a single-file, self-contained Windows executable:
```powershell
dotnet publish .\WindowsResourceMonitor.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o .\publish
```
Copy the published executable, `appsettings.json`, and `wwwroot\` folder to your service directory:
```powershell
New-Item -ItemType Directory C:\Services\WindowsResourceMonitor -Force
Copy-Item .\publish\* C:\Services\WindowsResourceMonitor\ -Recurse -Force
```

Register and start the service from **Administrator PowerShell** (use `sc.exe` rather than `sc`, which aliases `Set-Content` in PowerShell):
```powershell
# Create with automatic startup
sc.exe create WindowsResourceMonitor binPath= "C:\Services\WindowsResourceMonitor\WindowsResourceMonitor.exe" start= auto DisplayName= "Windows Resource Monitor"
sc.exe description WindowsResourceMonitor "Monitors system hardware telemetry and Windows drivers; hosts a live SignalR dashboard; dispatches multi-channel alerts."

# Configure automatic crash recovery
sc.exe failure WindowsResourceMonitor reset= 86400 actions= restart/5000/restart/5000/restart/30000

# Start, query, stop, or remove
sc.exe start WindowsResourceMonitor
sc.exe query WindowsResourceMonitor
sc.exe stop WindowsResourceMonitor
sc.exe delete WindowsResourceMonitor
```
The service runs under **LocalSystem** by default.

## 5. Mobile PWA & Remote Access via Tailscale
The dashboard includes mobile-responsive layouts, touch-friendly controls, and Progressive Web App (`Add to Home Screen`) metadata so it can be pinned as a full-screen app on Android/iOS.

To access the dashboard securely from your phone without opening public router ports:
1. Install **Tailscale** on both the Windows host and your mobile device, and sign into the same tailnet.
2. Add your machine's MagicDNS hostname (or `*` since Kestrel remains bound strictly to `127.0.0.1:5000`) to `AllowedHosts` in `appsettings.json`.
3. Proxy HTTPS traffic from your private tailnet to the local service:
   ```powershell
   tailscale serve --bg 5000
   ```
4. Open `https://<machine-name>.<tailnet>.ts.net` on your phone and tap **Add to Home Screen**.

## 6. Logs & Troubleshooting
* **Service Event Logs:** View live logs in the dashboard's **Service Logs** panel or query Windows Event Viewer:
  ```powershell
  Get-WinEvent -FilterHashtable @{LogName='Application'; ProviderName='WindowsResourceMonitor'} -MaxEvents 50 | Format-List TimeCreated,LevelDisplayName,Message
  ```
* **Service fails on startup:** Check the Application Event Log for *"Invalid configuration, service cannot start"*—it lists every invalid field in `appsettings.json`.
* **`400 Bad Request - Invalid Hostname`:** Add your Tailscale `.ts.net` domain (or `*`) to `AllowedHosts` in `C:\Services\WindowsResourceMonitor\appsettings.json` and restart the service.
* **`404` on `/index.html`:** Ensure the `wwwroot\` folder was copied beside `WindowsResourceMonitor.exe`.
* **CPU stays at `0%`:** Repair corrupted Windows performance counters from an elevated prompt with `lodctr /R`.
* **Status card shows `Degraded`:** Hardware sensor or WMI polling encountered a transient error; the service logs the failure and recovers automatically.

## 7. Permissions & Security Notes
| Area | Requirement |
|---|---|
| Service control (`sc.exe`) | **Administrator** PowerShell (Service Control Manager requires elevation). |
| Service account | `LocalSystem` (default) has full access to WMI, performance counters, and LibreHardwareMonitor kernel sensors. |
| WMI `Win32_SystemDriver` | Local read of `root\cimv2` (runs on an independent polling loop so slow WMI queries never block metric updates). |
| Outbound network | HTTPS `443` to `ntfy.sh` / `discord.com` and SMTP `587`/`465` to your mail host. No inbound firewall rule is required when using `127.0.0.1` + Tailscale Serve. |

* **Loopback Isolation:** Kestrel binds exclusively to `127.0.0.1:5000` unless `Dashboard:AllowNonLoopback` is explicitly set to `true`.
* **CSRF & Origin Protection:** State-changing endpoints (`POST /api/settings`, `POST /api/alerts/test`) require the `X-Requested-With: dashboard` header, and the SignalR hub enforces same-origin WebSocket handshakes.
* **Secret Redaction:** Notification passwords, tokens, and webhook URLs are never written to logs or exposed in telemetry snapshots.

## 8. Architecture Overview
```
                +-----------------------------+
                |   MonitoringWorker (hosted) |
                |  loop A: configurable (1s+) |---- IResourceMonitor (PerfCounters + LibreHardwareMonitor)
                |  loop B: configurable (10s) |---- IDriverMonitor   (WMI + Running->Stopped detector)
                +--+-----------+-----------+--+
                   |           |           |
        DashboardState    SignalR hub    IAlertService
        (history, latest,  (IHubContext)  (thresholds + thread-safe cooldowns)
         alerts, logs)         |               |  accepted alerts
                   |           |               v
                   |           |        bounded Channel<AlertEvent>
                   |           |               |
                   |           |        AlertService dispatcher (hosted)
                   |           |               v
                   |           |        INotificationService  --parallel-->  ntfy | Discord | Email
                   |           |               |  per-provider try/catch, 15 s timeout, retries
                   v           v               v
              MonitoringHub  -->  browser (wwwroot/index.html + app.js + Chart.js)
         (snapshot on connect)    live events: metrics, drivers, status, alert, alertDelivery
                                  Settings Modal --> POST /api/settings --> SettingsService (hot-reload)
```
* **MonitoringWorker** runs independent polling loops for hardware telemetry and WMI drivers; transient failures surface as a *Degraded* status without crashing the service.
* **DriverMonitor** tracks a per-driver *armed* state (set when `Running`, triggered when `Stopped`), preventing duplicate alerts while re-arming automatically if the driver restarts.
* **AlertService** uses an atomic `CooldownTracker` and a bounded `Channel<AlertEvent>` so slow external HTTP/SMTP providers never stall telemetry collection.
* **SettingsService** validates incoming changes from the web UI, merges them safely into `appsettings.json`, and triggers a live `IOptionsMonitor<T>` reload and SignalR snapshot broadcast.