# Windows Resource Monitor

A .NET 10 Windows Service that polls CPU/RAM every 2 s, watches Windows drivers through WMI, hosts a live
SignalR dashboard on `http://localhost:5000`, and sends alerts through ntfy.sh, Discord and email.

> The source was written without access to a Windows machine or the NuGet feed, so it has **not been compiled
> here**. Run `dotnet build` first; if a package version is unavailable, take the latest 4.x of MailKit or the
> latest 10.0.x of the Microsoft/System packages.

## 1. Prerequisites
* Windows 10/11 or Windows Server 2016+ (x64).
* **.NET 10 SDK** (LTS) to build: `dotnet --version` must print `10.0.x`. If you only have .NET 8, change
  `<TargetFramework>` to `net8.0` and the `10.0.0` package versions to `8.0.x`.
* The published exe is self-contained, so the target machine needs **no** .NET runtime.
* The browser needs internet access to `cdn.jsdelivr.net` (SignalR + Chart.js scripts). To run fully offline,
  download those two files into `wwwroot/` and change the two `<script src>` tags and the CSP in `Program.cs`.

## 2-4. Create, restore, configure
```powershell
cd WindowsResourceMonitor          # the unzipped folder
dotnet restore
dotnet build -c Release
```
Edit `appsettings.json` (all values are bound to strongly typed options and validated at startup; a bad value
stops the service with a clear message in the console / Windows Event Log).

### Secrets - do not commit them
Any setting can be overridden with an environment variable using `__` as the separator. For a Windows Service,
set them machine-wide (Administrator PowerShell) and restart the service:
```powershell
[Environment]::SetEnvironmentVariable("Email__Password",  "abcd efgh ijkl mnop", "Machine")
[Environment]::SetEnvironmentVariable("Ntfy__Token",      "tk_xxx",              "Machine")
[Environment]::SetEnvironmentVariable("Discord__WebhookUrl", "https://discord.com/api/webhooks/...", "Machine")
Restart-Service WindowsResourceMonitor
```
Alternatives: `appsettings.Production.json` kept outside source control with an NTFS ACL limited to SYSTEM and
Administrators, or any secret store you wire in as an extra configuration provider. Environment variables are
readable by local administrators; they are not encrypted.

## 5. ntfy.sh
1. Pick a long, unguessable topic, e.g. `wrm-8f3k2j9x-prod` (topics on the public server are not private).
2. Install the ntfy app on your phone and subscribe to that topic.
3. In `appsettings.json`: `"Ntfy": { "Enabled": true, "BaseUrl": "https://ntfy.sh", "Topic": "wrm-8f3k2j9x-prod" }`.
   Set `Token` only if you use a protected/self-hosted server.

## 6. Gmail App Password
1. Enable 2-Step Verification on the Google account.
2. Create an App Password at https://myaccount.google.com/apppasswords (16 characters).
3. Configure:
```json
"Email": {
  "Enabled": true, "Host": "smtp.gmail.com", "Port": 587, "UseStartTls": true,
  "Username": "you@gmail.com", "Password": "", "From": "you@gmail.com",
  "Recipients": [ "you@gmail.com", "ops@example.com" ]
}
```
Put the password in `Email__Password`. For implicit TLS use `Port: 465`, `UseStartTls: false`, `UseSslOnConnect: true`.
TLS is mandatory; the validator rejects plaintext SMTP.

## 7. Discord (optional)
Server settings -> Integrations -> Webhooks -> New Webhook -> Copy URL. Set `"Discord": { "Enabled": true }`
and `Discord__WebhookUrl`. Only `https://discord.com/api/webhooks/...` style URLs are accepted.

## 8-10. Run in console mode and test
```powershell
dotnet run -c Release            # run from the project folder; Ctrl+C stops it gracefully
```
Open http://localhost:5000. You should see the cards fill in within ~3 s, charts scroll, and the connection pill
show **Live**. Click **Test Alert**: every enabled provider receives a `[TEST]` alert and the toast lists
per-provider success/failure (HTTP 200 = all OK, 502 = at least one failed, 409 = none enabled, 429 = wait 10 s).
Test alerts bypass the real cooldowns and change no monitoring state.

To force a real CPU alert for testing, temporarily set `Monitoring:CpuThresholdPercent` to `5`, restart, and
wait; set `Alerts:CpuCooldownSeconds` to `30` to watch the cooldown.

## 11. Publish (self-contained single file)
```powershell
dotnet publish .\WindowsResourceMonitor.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o .\publish
```
Result: `.\publish\WindowsResourceMonitor.exe` (single-file, self-contained) **plus** `appsettings.json` and the
`wwwroot\` folder next to it. Static files and the config stay outside the exe on purpose so you can edit them.
Copy the **whole** `publish` folder:
```powershell
New-Item -ItemType Directory C:\Services\WindowsResourceMonitor -Force
Copy-Item .\publish\* C:\Services\WindowsResourceMonitor\ -Recurse -Force
```

## 12-13. Install, start, verify (Administrator PowerShell)
`sc` is an alias of `Set-Content` in PowerShell - always type `sc.exe`. Note the mandatory space after each `=`.
```powershell
# 1. Create (3. auto-start)
sc.exe create WindowsResourceMonitor binPath= "C:\Services\WindowsResourceMonitor\WindowsResourceMonitor.exe" start= auto DisplayName= "Windows Resource Monitor"
sc.exe description WindowsResourceMonitor "Monitors CPU, RAM and Windows drivers; serves a local dashboard; sends alerts."
# optional: restart automatically after a crash
sc.exe failure WindowsResourceMonitor reset= 86400 actions= restart/5000/restart/5000/restart/30000

# 2. Start
sc.exe start WindowsResourceMonitor

# 4. Query status
sc.exe query WindowsResourceMonitor

# 5. Stop
sc.exe stop WindowsResourceMonitor

# 6. Uninstall
sc.exe delete WindowsResourceMonitor
```
The service runs as **LocalSystem** by default.

Verify in `services.msc`: find **Windows Resource Monitor**, Status = *Running*, Startup type = *Automatic*.
Then browse to http://localhost:5000 (the port comes from `Dashboard:Url`; restart the service after changing it).

After editing `appsettings.json` or environment variables: `Restart-Service WindowsResourceMonitor`.

## 14. Logs and troubleshooting
* Console mode: logs print to the console (`Logging:LogLevel:Default` = `Debug` shows every 2 s sample).
* Service mode: **Event Viewer -> Windows Logs -> Application**, source `WindowsResourceMonitor`, or
  `Get-WinEvent -FilterHashtable @{LogName='Application'; ProviderName='WindowsResourceMonitor'} -MaxEvents 50 | Format-List TimeCreated,LevelDisplayName,Message`
* Service fails to start immediately: look for *"Invalid configuration, service cannot start"* (lists every bad
  setting) in the Application log.
* Dashboard blank / "SignalR client failed to load": the browser cannot reach cdn.jsdelivr.net.
* `404` on `/`: `wwwroot` was not copied beside the exe.
* CPU stays at 0 / "failed to initialise counter": repair counters with `lodctr /R` from an elevated prompt.
* Gmail "authentication failed": you need an App Password, not the account password.
* Port in use: change `Dashboard:Url` (e.g. `http://localhost:5050`) and restart.
* Status card shows **Degraded**: CPU/RAM collection or WMI is failing; the service keeps retrying and recovers
  automatically (one log line on first failure, one per 30 consecutive failures, one on recovery).

## 15. Uninstall
`sc.exe stop WindowsResourceMonitor` then `sc.exe delete WindowsResourceMonitor`, then delete
`C:\Services\WindowsResourceMonitor` and any machine environment variables you created.

---

## Permissions and prerequisites
| Area | Requirement |
|---|---|
| Install/start/stop the service | **Administrator** PowerShell (SCM operations need elevation). |
| Running as a service | LocalSystem (default) needs nothing else. A custom account needs "Log on as a service". |
| WMI `Win32_SystemDriver` | Local read of `root\cimv2` works for LocalSystem and Administrators (Authenticated Users have default read access on most builds). No remote WMI/DCOM is used. A locked-down WMI ACL would need Enable Account + Remote Enable... for a custom account. |
| Performance counters | LocalSystem/Administrators can read them. A custom account must be in **Performance Monitor Users**. RAM is read through `GlobalMemoryStatusEx`, which needs no privilege. |
| Outbound network | HTTPS 443 to ntfy.sh / discord.com, SMTP 587 (or 465) to your mail host. No inbound firewall rule is needed for the localhost dashboard. |
| Event Log | The service registers its Event Log source on first write (works as LocalSystem). |

Windows-specific limits: `PerformanceCounter` returns 0 for its first sample (the app primes it and waits 1 s) and
uses `% Processor Time`, which can differ slightly from Task Manager's "utility"-based figure. Counter names are
resolved through the English counter database, but a corrupt counter registry needs `lodctr /R`. WMI queries can
take a few seconds, so drivers poll in their own loop and never delay the 2 s metrics loop.

## Security notes
* Kestrel binds **only** to the configured loopback URL; startup fails if `Dashboard:Url` is not loopback unless
  `Dashboard:AllowNonLoopback` is `true`.
* `AllowedHosts` (`localhost;127.0.0.1;[::1]`) makes ASP.NET Core reject any other `Host` header, which defeats
  DNS-rebinding attacks against the local dashboard. The SignalR hub also rejects cross-origin WebSocket handshakes.
* `POST /api/alerts/test` requires the `X-Requested-With: dashboard` header (blocks cross-site form posts), has a
  1 KB body cap and a 10 s throttle, takes no user-supplied input and cannot be pointed at another URL.
* No secret ever reaches the API responses, SignalR messages or logs. Provider errors are curated strings
  (e.g. "SMTP authentication failed"), never raw exception text.
* Discord webhook URLs are validated against discord.com; outbound clients have a 15 s timeout, no redirects.
* The dashboard shows host name, driver paths and resource usage with **no login**. Treat it as sensitive.

### Exposing the dashboard to another machine (deliberately)
1. `Dashboard:Url` = `http://0.0.0.0:5000` (or a specific NIC address) and `Dashboard:AllowNonLoopback` = `true`.
2. Add the host names/IPs people will use to `AllowedHosts`, e.g. `"monitor.corp.local;10.0.0.5"`.
3. There is **no built-in authentication or TLS**. Do not put this on an untrusted network as-is. Preferably keep it on
   loopback and publish it through a reverse proxy (IIS ARR, nginx, Caddy) that provides HTTPS and authentication
   (Windows auth, OIDC, basic auth over TLS), forwarding WebSocket upgrades for `/hubs/monitoring`. Otherwise add
   ASP.NET Core authentication + `RequireAuthorization()` on the hub and endpoint yourself.
4. Open the Windows Firewall inbound rule for that single port and restrict it to trusted source addresses:
   `New-NetFirewallRule -DisplayName "WRM dashboard" -Direction Inbound -Protocol TCP -LocalPort 5000 -RemoteAddress 10.0.0.0/24 -Action Allow`
5. The same-origin check on the hub still applies, so the page must be served by the same host it connects to.

---

## Architecture overview
```
                +-----------------------------+
                |   MonitoringWorker (hosted) |
                |  loop A: every 2 s          |---- IResourceMonitor (PerformanceCounter + GlobalMemoryStatusEx)
                |  loop B: every 10 s         |---- IDriverMonitor   (WMI + Running->Stopped detector)
                +--+-----------+-----------+--+
                   |           |           |
        DashboardState    SignalR hub    IAlertService
        (history, latest,  (IHubContext)  (thresholds + thread-safe cooldowns)
         recent alerts)          |               |  accepted alerts
                   |             |               v
                   |             |        bounded Channel<AlertEvent>
                   |             |               |
                   |             |        AlertService dispatcher (hosted)
                   |             |               v
                   |             |        INotificationService  --parallel-->  ntfy | Discord | Email
                   |             |               |  per-provider try/catch, 60 s timeout, retries
                   v             v               v
              MonitoringHub  -->  browser (wwwroot/index.html + app.js, Chart.js)
         (snapshot on connect)    live events: metrics, drivers, status, alert, alertDelivery
                                  Test Alert button --> POST /api/alerts/test --> IAlertService.SendTestAlertAsync
```
* **MonitoringWorker** owns the two polling loops. Each cycle has its own try/catch; failures are logged (throttled),
  surface as a *Degraded* status, and the counter is re-created. Monitoring never calls HTTP or SMTP code.
* **ResourceMonitor / DriverMonitor** are pure data sources. `DriverMonitor` keeps a per-driver *armed* flag: set when
  a driver is seen Running, consumed when it is seen Stopped. This gives baseline-safe, duplicate-free alerts and
  re-arms automatically when the driver runs again.
* **AlertService** decides *whether* to alert. `CooldownTracker.TryAcquire` is an atomic check-and-set under a lock, keyed
  by `cpu-high`, `ram-high`, `driver-stopped:<name>`. If more than `MaxDriverAlertsPerScan` drivers stop at once, one
  grouped alert replaces the burst. Accepted alerts go into a bounded queue so slow providers never stall monitoring.
* **NotificationService** fans out to every enabled `INotificationProvider` in parallel; one provider's failure or
  timeout never affects the others. Providers retry transient errors (3 attempts, exponential back-off).
* **DashboardState** is the single lock-protected store for the latest metrics, rolling history (default 120 samples),
  drivers and recent alerts. The hub sends its snapshot on every (re)connect, so browsers recover from disconnects
  without special handling.
* **Dashboard** is plain HTML/CSS/JS. SignalR reconnects forever (0 s, 2 s, 4 s ... capped at 15 s).

Behaviour notes: a CPU/RAM alert fires on the first sample above threshold (no smoothing) and is then suppressed for
its cooldown; if every provider fails, the cooldown still applies (no retry storm). Alerts queued at the moment of
shutdown are not persisted. Configuration is read at startup - restart the service after editing it.
