# Monitoring

Windows Resource Monitor collects system telemetry and Windows driver state for the live dashboard and alerting system.

## Metrics

The dashboard covers:

- CPU utilization
- GPU utilization
- RAM utilization
- CPU temperature
- GPU temperature
- storage capacity
- network throughput
- top resource-consuming processes
- service health
- Windows drivers

Hardware sensor availability depends on the host hardware and sensor support.

## Polling

Resource metrics default to every 2 seconds:

```json
"PollIntervalSeconds": 2
```

Drivers default to every 10 seconds:

```json
"DriverPollIntervalSeconds": 10
```

The loops are independent.

## Chart history

`HistorySize` controls the number of samples retained for dashboard charts.

Default:

```text
120
```

Valid range:

```text
10–1000
```

## Thresholds

Default alert thresholds:

| Metric | Default |
|---|---:|
| CPU utilization | 90% |
| RAM utilization | 90% |
| GPU utilization | 95% |
| CPU package temperature | 85°C |
| GPU core temperature | 85°C |
| Disk capacity | 90% |

Thresholds determine alert conditions; they are not hard operating limits.

## Alert severity

CPU, RAM, and GPU utilization alerts are warnings.

CPU and GPU temperature alerts are critical.

## Cooldowns

Default cooldowns:

- CPU: 300 seconds
- RAM: 300 seconds
- GPU: 300 seconds
- Temperature: 300 seconds
- Disk: 3600 seconds
- Driver: 300 seconds

Cooldowns prevent repeated notifications while a condition remains active.

## Disk monitoring

Disk capacity uses its own threshold and cooldown. The default threshold is 90% capacity and the default cooldown is one hour.

## Driver monitoring

Drivers are collected through WMI `Win32_SystemDriver`.

The dashboard exposes name, display name, state, start mode, status, and binary path.

### Baseline

The first driver scan establishes the baseline. Already-stopped drivers are not treated as newly stopped.

### Transition detection

Only an armed driver transitioning to `Stopped` creates a new driver alert.

A stopped driver does not repeatedly alert on every scan. Running it again re-arms it.

## Driver alert protection

`MaxDriverAlertsPerScan` limits driver alert fan-out.

Default:

```text
5
```

This helps avoid notification storms when many drivers stop in a single scan.

## Degraded state

Monitoring failures are caught and retried. A transient hardware or WMI problem can therefore produce `Degraded` status while the service remains alive.

## Initial CPU sample

Windows performance counters require multiple samples for meaningful utilization calculations. The monitoring loop waits briefly after initialization before collecting its first normal sample.
