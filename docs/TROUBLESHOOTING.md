# Troubleshooting

## Service does not start

Check:

```powershell
sc.exe query WindowsResourceMonitor
```

Then inspect the Windows Application Event Log.

Configuration is validated on startup. Look for messages indicating invalid configuration.

## Dashboard returns 404

Ensure the deployment contains:

```text
WindowsResourceMonitor.exe
appsettings.json
wwwroot\
```

A missing `wwwroot` commonly causes `/index.html` to return `404`.

## Dashboard is unreachable

Test locally:

```text
http://127.0.0.1:5000
```

If local access works, inspect `Dashboard:Url`, `Dashboard:AllowNonLoopback`, `AllowedHosts`, Tailscale Serve, and firewall/network policy.

## `400 Bad Request - Invalid Hostname`

Add the hostname being used to `AllowedHosts`.

For Tailscale, add the `.ts.net` hostname and restart.

## CPU stays at 0%

Repair Windows performance counters from an elevated prompt:

```powershell
lodctr /R
```

Then restart the service and allow several samples to be collected.

## Status is `Degraded`

Check the dashboard Service Logs panel and Windows Event Log.

The resource and driver loops are independent and retry after failures, so a transient failure can leave the service running in a degraded state.

## Driver scanning fails

The driver monitor uses WMI `Win32_SystemDriver`.

Check:

1. Service logs.
2. WMI health.
3. Service account permissions.
4. Whether later scans recover.

## Driver alert appears only once

This is expected.

Driver alerts are transition-based. A driver must first be observed running, then stop to create an alert. It is disarmed after the alert and re-armed when it runs again.

## ntfy notifications fail

Check:

- `Ntfy:Enabled`
- `BaseUrl`
- `Topic`
- subscription in the ntfy app
- token requirements
- outbound HTTPS connectivity

Use **Test Alert**.

## Discord notifications fail

Check:

- provider enabled
- webhook URL
- webhook still exists
- outbound HTTPS connectivity

Use **Test Alert**.

## Email notifications fail

Check:

- SMTP host
- port
- username
- App Password/password
- TLS mode
- sender
- recipients
- outbound firewall policy

TLS is mandatory.

## Settings are rejected

Verify values against the ranges in [Configuration](CONFIGURATION.md).

The dashboard validates typed monitoring and alert settings before writing them.

## Settings do not persist

Check that the service account can write `appsettings.json` in the deployed directory.

If the value was supplied as an environment variable, restart the service after changing it.

## Notification storm

Driver alerts are protected by cooldowns and `MaxDriverAlertsPerScan`.

## Event Log

```powershell
Get-WinEvent -FilterHashtable @{
    LogName='Application'
    ProviderName='WindowsResourceMonitor'
} -MaxEvents 50 |
Format-List TimeCreated,LevelDisplayName,Message
```

## Useful service commands

```powershell
sc.exe query WindowsResourceMonitor
sc.exe start WindowsResourceMonitor
sc.exe stop WindowsResourceMonitor
Restart-Service WindowsResourceMonitor
```

## Recovery procedure

1. Stop the service.
2. Validate `appsettings.json`.
3. Verify the executable and `wwwroot`.
4. Start the service.
5. Check Event Log.
6. Open the dashboard locally.
7. Review Service Logs.
8. Run **Test Alert** if notifications are involved.
9. Investigate remote access only after local operation is confirmed.
