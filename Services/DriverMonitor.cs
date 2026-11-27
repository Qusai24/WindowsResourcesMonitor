using System.Management;
using WindowsResourceMonitor.Models;

namespace WindowsResourceMonitor.Services;

public sealed record DriverTransition(string Name, string OldState, string NewState);

public sealed record DriverScanResult(
    IReadOnlyList<DriverInfo> Drivers,
    IReadOnlyList<DriverTransition> Transitions,
    IReadOnlyList<DriverInfo> NewlyStopped,
    bool IsBaseline);

public interface IDriverMonitor
{
    Task<DriverScanResult> ScanAsync(CancellationToken ct);
}

/// <summary>
/// Queries Win32_SystemDriver and detects Running -> Stopped transitions.
///
/// A driver is "armed" once it has been observed Running. Only an armed driver that is later observed
/// Stopped raises an alert (and is disarmed). This means:
///   * drivers discovered as Stopped at startup never alert (they are never armed),
///   * Running -> Stop Pending -> Stopped still alerts exactly once,
///   * a stopped driver does not re-alert on every scan,
///   * if it runs again it is re-armed, so a later stop alerts again.
/// </summary>
public sealed class DriverMonitor : IDriverMonitor
{
    private const string Query =
        "SELECT Name, DisplayName, State, StartMode, Status, PathName FROM Win32_SystemDriver";

    private readonly object _gate = new();
    private readonly Dictionary<string, string> _lastStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _armed = new(StringComparer.OrdinalIgnoreCase);
    private bool _baselineDone;

    public Task<DriverScanResult> ScanAsync(CancellationToken ct) =>
        Task.Run(() => Analyze(QueryDrivers(ct)), ct);

    private static IReadOnlyList<DriverInfo> QueryDrivers(CancellationToken ct)
    {
        var scope = new ManagementScope(@"\\.\root\cimv2",
            new ConnectionOptions { Timeout = TimeSpan.FromSeconds(20) });
        scope.Connect();

        var options = new System.Management.EnumerationOptions
        {
            Timeout = TimeSpan.FromSeconds(30),
            ReturnImmediately = false
        };

        using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(Query), options);
        using var results = searcher.Get();

        var drivers = new List<DriverInfo>(512);
        foreach (ManagementBaseObject item in results)
        {
            using (item)
            {
                ct.ThrowIfCancellationRequested();

                var name = item["Name"] as string;
                if (string.IsNullOrWhiteSpace(name)) continue;

                drivers.Add(new DriverInfo(
                    name,
                    item["DisplayName"] as string ?? name,
                    item["State"] as string ?? "Unknown",
                    item["StartMode"] as string ?? "Unknown",
                    item["Status"] as string ?? "Unknown",
                    item["PathName"] as string));
            }
        }

        drivers.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return drivers;
    }

    private DriverScanResult Analyze(IReadOnlyList<DriverInfo> drivers)
    {
        var transitions = new List<DriverTransition>();
        var newlyStopped = new List<DriverInfo>();

        lock (_gate)
        {
            var isBaseline = !_baselineDone;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var driver in drivers)
            {
                seen.Add(driver.Name);

                if (_lastStates.TryGetValue(driver.Name, out var previous) &&
                    !string.Equals(previous, driver.State, StringComparison.OrdinalIgnoreCase))
                {
                    transitions.Add(new DriverTransition(driver.Name, previous, driver.State));
                }

                if (driver.State.Equals("Running", StringComparison.OrdinalIgnoreCase))
                {
                    _armed.Add(driver.Name);
                }
                else if (driver.State.Equals("Stopped", StringComparison.OrdinalIgnoreCase) &&
                         _armed.Remove(driver.Name))
                {
                    newlyStopped.Add(driver);
                }

                _lastStates[driver.Name] = driver.State;
            }

            // Forget drivers that no longer exist so memory stays bounded.
            foreach (var gone in _lastStates.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                _lastStates.Remove(gone);
                _armed.Remove(gone);
            }

            _baselineDone = true;
            return new DriverScanResult(drivers, transitions, newlyStopped, isBaseline);
        }
    }
}
