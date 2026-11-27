# Remote Access

Windows Resource Monitor is local-first. The default dashboard listens on loopback:

```text
http://127.0.0.1:5000
```

The dashboard has no built-in authentication.

## Tailscale

The documented private remote-access approach is:

1. Install Tailscale on the Windows host.
2. Install Tailscale on the phone.
3. Sign both devices into the same tailnet.
4. Add the Tailscale hostname to `AllowedHosts`.
5. Proxy the local service with Tailscale Serve.

```powershell
tailscale serve --bg 5000
```

Then open the generated HTTPS Tailscale URL on the phone.

## Allowed hosts

Default:

```json
"AllowedHosts": "localhost;127.0.0.1;[::1]"
```

Add the machine's `.ts.net` hostname for Tailscale access.

## Mobile PWA

The dashboard includes mobile-responsive layouts and PWA metadata. After opening the private HTTPS URL, use **Add to Home Screen** on a supported mobile browser.

## Non-loopback binding

The application exposes:

```json
"Dashboard": {
  "Url": "http://0.0.0.0:5000",
  "AllowNonLoopback": true
}
```

only as an explicit opt-in pattern. Do not expose the unauthenticated dashboard directly to an untrusted network.

## Recommended topology

```text
Phone
  |
  | HTTPS
  v
Tailscale
  |
  v
Windows host
  |
  | localhost:5000
  v
Windows Resource Monitor
```

This avoids opening a public router port.

## Troubleshooting

### 400 Bad Request / Invalid Hostname

Add the Tailscale `.ts.net` hostname to `AllowedHosts` and restart.

### Local access works but remote access does not

Check Tailscale connectivity, `tailscale serve`, `AllowedHosts`, and the configured dashboard URL.

### 404 on `/index.html`

Confirm `wwwroot\` is deployed beside the executable.
