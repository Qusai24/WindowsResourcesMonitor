# Security

Windows Resource Monitor is local-first and has no built-in user authentication. Treat the dashboard as a trusted local application unless you add an external access-control boundary.

## Network exposure

Default:

```text
127.0.0.1:5000
```

Loopback binding is the safest default because the dashboard is unauthenticated.

## Authentication

There is no built-in login system.

Do not expose the dashboard directly to an untrusted network.

For remote personal access, prefer a private network such as Tailscale.

## Non-loopback access

`Dashboard:AllowNonLoopback` is an explicit opt-in safety switch.

If enabled, provide access control outside the application.

## Secrets

Sensitive configuration includes:

- ntfy tokens
- Discord webhook URLs
- SMTP passwords

The repository ignores `appsettings.json` and supports environment-variable overrides.

```powershell
[Environment]::SetEnvironmentVariable("Email__Password", "secret", "Machine")
[Environment]::SetEnvironmentVariable("Ntfy__Token", "token", "Machine")
[Environment]::SetEnvironmentVariable("Discord__WebhookUrl", "webhook", "Machine")
```

Never commit production secrets.

## HTTP security headers

The application sets:

- `X-Content-Type-Options: nosniff`
- `X-Frame-Options: DENY`
- `Referrer-Policy: no-referrer`
- Content Security Policy
- `frame-ancestors 'none'`
- `base-uri 'none'`
- `form-action 'self'`

## CSRF and origin controls

State-changing endpoints require:

```text
X-Requested-With: dashboard
```

SignalR enforces same-origin WebSocket handshakes.

These are request-integrity controls, not authentication.

## Service identity

The Windows Service runs as `LocalSystem` by default.

This account is highly privileged. Protect the service directory, executable, and configuration from unauthorized writes.

## Outbound network

The application can connect outbound to:

- ntfy over HTTPS
- Discord over HTTPS
- an SMTP server

The documented local + Tailscale setup does not require an inbound firewall rule for the monitoring service.

## Recommended deployment

```text
Internet
   X
   |
Router
   |
Windows host
   |
127.0.0.1:5000
   |
Windows Resource Monitor
```

For private remote access:

```text
Phone
   |
Tailscale
   |
Windows host
   |
127.0.0.1:5000
   |
Windows Resource Monitor
```
