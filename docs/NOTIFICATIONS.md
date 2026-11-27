# Notifications

Windows Resource Monitor supports:

- ntfy
- Discord webhooks
- SMTP email

Providers are independently enabled and can be configured in `appsettings.json` or through the dashboard Settings modal.

## Delivery architecture

```text
MonitoringWorker
      |
      v
AlertService
      |
      v
bounded AlertEvent queue
      |
      v
NotificationService
      |
      +---- ntfy
      +---- Discord
      +---- SMTP email
```

External notification delivery is separated from telemetry collection. Outbound HTTP clients use a 15-second timeout.

## ntfy

```json
"Ntfy": {
  "Enabled": true,
  "BaseUrl": "https://ntfy.sh",
  "Topic": "your-unguessable-topic",
  "Token": ""
}
```

1. Choose a long, unguessable topic.
2. Subscribe to it in the ntfy app.
3. Enable the provider.
4. Set `BaseUrl` and `Topic`.
5. Add a token only when required.
6. Use **Test Alert**.

Public ntfy topics are not private. Treat the topic as a secret-like routing value.

## Discord

Create a webhook in the target Discord server and configure:

```json
"Discord": {
  "Enabled": true,
  "WebhookUrl": "https://discord.com/api/webhooks/..."
}
```

Do not commit a real webhook URL.

## SMTP email

Example:

```json
"Email": {
  "Enabled": true,
  "Host": "smtp.gmail.com",
  "Port": 587,
  "UseStartTls": true,
  "UseSslOnConnect": false,
  "Username": "you@example.com",
  "Password": "",
  "From": "you@example.com",
  "Recipients": ["you@example.com"]
}
```

For Gmail, use an App Password rather than the normal account password.

TLS is mandatory. `UseSslOnConnect` supports implicit TLS, while `UseStartTls` supports explicit STARTTLS.

## Test alerts

**Test Alert** sends a `[TEST]` notification through all enabled providers. It has a separate 10-second throttle and does not consume normal alert cooldowns.

## Alert cooldowns

Cooldowns prevent repeated notifications while a condition remains above its threshold. CPU, RAM, GPU, temperature, disk, and driver alerts have separate cooldown settings.

## Driver notifications

Driver alerts are transition-based:

1. A driver is observed as `Running`.
2. It becomes armed.
3. A later `Stopped` state can trigger an alert.
4. It is disarmed after that alert.
5. If it returns to `Running`, it is armed again.

A driver already stopped during the initial baseline does not immediately alert.

## Secrets

Prefer environment variables:

```powershell
[Environment]::SetEnvironmentVariable("Email__Password", "secret", "Machine")
[Environment]::SetEnvironmentVariable("Ntfy__Token", "token", "Machine")
[Environment]::SetEnvironmentVariable("Discord__WebhookUrl", "webhook", "Machine")
```

Never commit passwords, tokens, or webhook URLs.
