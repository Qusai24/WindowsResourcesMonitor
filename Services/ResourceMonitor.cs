using System.ComponentModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
using Microsoft.Extensions.Options;
using WindowsResourceMonitor.Configuration;
using WindowsResourceMonitor.Models;

namespace WindowsResourceMonitor.Services;

public interface IResourceMonitor
{
    bool IsInitialized { get; }
    void Initialize();
    void Reset();
    SystemMetrics Collect();
}

public sealed class ResourceMonitor(
    TimeProvider timeProvider,
    IOptionsMonitor<MonitoringOptions> options,
    ILogger<ResourceMonitor> logger)
    : IResourceMonitor, IDisposable
{
    private readonly object _gate = new();
    private PerformanceCounter? _cpuCounter;
    private Computer? _computer;
    private bool _sensorsAvailable;

    // Network delta tracking
    private long _lastNetRx;
    private long _lastNetTx;
    private DateTimeOffset _lastNetSample = DateTimeOffset.MinValue;

    // Process CPU delta tracking
    private Dictionary<int, (TimeSpan CpuTime, DateTimeOffset SampledAt)> _procTimes = new();

    public bool IsInitialized
    {
        get { lock (_gate) return _cpuCounter is not null; }
    }

    public void Initialize()
    {
        lock (_gate)
        {
            _cpuCounter?.Dispose();
            _cpuCounter = null;

            var counter = new PerformanceCounter("Processor", "% Processor Time", "_Total", readOnly: true);
            try
            {
                counter.NextValue(); // prime first sample
            }
            catch
            {
                counter.Dispose();
                throw;
            }

            _cpuCounter = counter;

            if (options.CurrentValue.EnableHardwareSensors && _computer is null)
            {
                try
                {
                    var computer = new Computer
                    {
                        IsCpuEnabled = true,
                        IsGpuEnabled = true,
                        IsMotherboardEnabled = true,
                        IsControllerEnabled = true
                    };
                    computer.Open();
                    _computer = computer;
                    _sensorsAvailable = true;
                    logger.LogInformation("LibreHardwareMonitor sensors initialised.");
                }
                catch (Exception ex)
                {
                    _sensorsAvailable = false;
                    logger.LogWarning(ex, "Hardware sensors unavailable (run elevated for full CPU/GPU/fan telemetry).");
                }
            }

            // Prime network & process baselines
            var (rx, tx) = ReadTotalNetworkBytes();
            _lastNetRx = rx;
            _lastNetTx = tx;
            _lastNetSample = timeProvider.GetUtcNow();
            CollectTopProcesses(_lastNetSample);
        }

        logger.LogInformation("Resource monitor initialised.");
    }

    public void Reset()
    {
        lock (_gate)
        {
            _cpuCounter?.Dispose();
            _cpuCounter = null;
        }
    }

    public SystemMetrics Collect()
    {
        var now = timeProvider.GetUtcNow();
        float cpu;
        HardwareMetrics hardware;

        lock (_gate)
        {
            if (_cpuCounter is null)
                throw new InvalidOperationException("Resource monitor has not been initialised.");
            cpu = _cpuCounter.NextValue();
            hardware = CollectHardwareSensors();
        }

        var cpuPercent = float.IsFinite(cpu) ? Math.Round(Math.Clamp(cpu, 0f, 100f), 1) : 0d;

        // Physical RAM
        var status = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GlobalMemoryStatusEx failed.");

        var total = (long)status.ullTotalPhys;
        var available = (long)status.ullAvailPhys;
        var used = Math.Max(0, total - available);
        var ramPercent = total > 0 ? Math.Round(used * 100.0 / total, 1) : 0d;

        var uptimeSeconds = Environment.TickCount64 / 1000L;
        var network = CollectNetwork(now);
        var disks = CollectDisks();
        var topProcesses = CollectTopProcesses(now);

        return new SystemMetrics(
            now,
            cpuPercent,
            total,
            available,
            used,
            ramPercent,
            uptimeSeconds,
            network,
            disks,
            topProcesses,
            hardware);
    }

    private NetworkMetrics CollectNetwork(DateTimeOffset now)
    {
        var (rx, tx) = ReadTotalNetworkBytes();
        var elapsed = (now - _lastNetSample).TotalSeconds;
        double downMbps = 0;
        double upMbps = 0;

        if (elapsed > 0.1 && _lastNetSample != DateTimeOffset.MinValue)
        {
            downMbps = Math.Max(0, (rx - _lastNetRx) * 8.0 / (elapsed * 1_000_000.0));
            upMbps = Math.Max(0, (tx - _lastNetTx) * 8.0 / (elapsed * 1_000_000.0));
        }

        _lastNetRx = rx;
        _lastNetTx = tx;
        _lastNetSample = now;

        return new NetworkMetrics(Math.Round(downMbps, 2), Math.Round(upMbps, 2), rx, tx);
    }

    private static (long Rx, long Tx) ReadTotalNetworkBytes()
    {
        long rx = 0, tx = 0;
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;

            var stats = nic.GetIPStatistics();
            rx += stats.BytesReceived;
            tx += stats.BytesSent;
        }
        return (rx, tx);
    }

    private static IReadOnlyList<DiskDriveMetric> CollectDisks()
    {
        var list = new List<DiskDriveMetric>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (!drive.IsReady || drive.DriveType != DriveType.Fixed)
                continue;

            var total = drive.TotalSize;
            var free = drive.AvailableFreeSpace;
            var used = Math.Max(0, total - free);
            var pct = total > 0 ? Math.Round(used * 100.0 / total, 1) : 0d;

            list.Add(new DiskDriveMetric(
                drive.Name.TrimEnd('\\'),
                string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Local Disk" : drive.VolumeLabel,
                total,
                free,
                used,
                pct));
        }
        return list;
    }

    private IReadOnlyList<ProcessMetric> CollectTopProcesses(DateTimeOffset now)
    {
        var nextMap = new Dictionary<int, (TimeSpan CpuTime, DateTimeOffset SampledAt)>();
        var results = new List<ProcessMetric>();
        var coreCount = Math.Max(1, Environment.ProcessorCount);

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id <= 4) continue; // skip Idle and System

                var cpuTime = proc.TotalProcessorTime;
                var mem = proc.WorkingSet64;
                nextMap[proc.Id] = (cpuTime, now);

                double cpuPct = 0;
                if (_procTimes.TryGetValue(proc.Id, out var prev))
                {
                    var wallMs = (now - prev.SampledAt).TotalMilliseconds;
                    if (wallMs > 50)
                    {
                        var cpuMs = (cpuTime - prev.CpuTime).TotalMilliseconds;
                        cpuPct = Math.Clamp(cpuMs / (wallMs * coreCount) * 100.0, 0, 100);
                    }
                }

                results.Add(new ProcessMetric(proc.Id, proc.ProcessName, Math.Round(cpuPct, 1), mem));
            }
            catch
            {
                // Protected system process exited or access denied
            }
            finally
            {
                proc.Dispose();
            }
        }

        _procTimes = nextMap;

        return results
            .OrderByDescending(p => p.CpuPercent)
            .ThenByDescending(p => p.MemoryBytes)
            .Take(5)
            .ToArray();
    }

    private HardwareMetrics CollectHardwareSensors()
    {
        if (!_sensorsAvailable || _computer is null)
            return new HardwareMetrics(false, null, null, null, null, null, null, null, null, []);

        try
        {
            string? cpuName = null;
            double? cpuTemp = null;
            double? cpuPower = null;
            string? gpuName = null;
            double? gpuLoad = null;
            double? gpuTemp = null;
            double? vramUsed = null;
            double? vramTotal = null;
            var fans = new List<FanReading>();

            foreach (var hw in _computer.Hardware)
            {
                hw.Update();
                foreach (var sub in hw.SubHardware)
                    sub.Update();

                if (hw.HardwareType == HardwareType.Cpu)
                {
                    cpuName = hw.Name;
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType == SensorType.Temperature && s.Value.HasValue &&
                            (s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                             s.Name.Contains("Core Max", StringComparison.OrdinalIgnoreCase) ||
                             cpuTemp is null))
                        {
                            cpuTemp = Math.Round(s.Value.Value, 1);
                        }
                        else if (s.SensorType == SensorType.Power && s.Value.HasValue &&
                                 s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase))
                        {
                            cpuPower = Math.Round(s.Value.Value, 1);
                        }
                    }
                }
                else if (hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                {
                    gpuName ??= hw.Name;
                    foreach (var s in hw.Sensors)
                    {
                        if (!s.Value.HasValue) continue;

                        if (s.SensorType == SensorType.Load &&
                            s.Name.Equals("GPU Core", StringComparison.OrdinalIgnoreCase))
                        {
                            gpuLoad = Math.Round(s.Value.Value, 1);
                        }
                        else if (s.SensorType == SensorType.Temperature &&
                                 (s.Name.Equals("GPU Core", StringComparison.OrdinalIgnoreCase) || gpuTemp is null))
                        {
                            gpuTemp = Math.Round(s.Value.Value, 1);
                        }
                        else if (s.SensorType == SensorType.SmallData)
                        {
                            if (s.Name.Equals("GPU Memory Used", StringComparison.OrdinalIgnoreCase))
                                vramUsed = Math.Round(s.Value.Value, 0);
                            else if (s.Name.Equals("GPU Memory Total", StringComparison.OrdinalIgnoreCase))
                                vramTotal = Math.Round(s.Value.Value, 0);
                        }
                    }
                }

                CollectFansRecursive(hw, fans);
            }

            return new HardwareMetrics(
                true,
                cpuName,
                cpuTemp,
                cpuPower,
                gpuName,
                gpuLoad,
                gpuTemp,
                vramUsed,
                vramTotal,
                fans);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Sensor read cycle failed.");
            return new HardwareMetrics(false, null, null, null, null, null, null, null, null, []);
        }
    }

    private static void CollectFansRecursive(IHardware hw, List<FanReading> fans)
    {
        foreach (var s in hw.Sensors)
        {
            if (s.SensorType == SensorType.Fan && s.Value is > 0)
                fans.Add(new FanReading(s.Name, Math.Round(s.Value.Value, 0)));
        }

        foreach (var sub in hw.SubHardware)
            CollectFansRecursive(sub, fans);
    }

    public void Dispose()
    {
        Reset();
        lock (_gate)
        {
            try { _computer?.Close(); } catch { /* ignore shutdown errors */ }
            _computer = null;
            _sensorsAvailable = false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);
}