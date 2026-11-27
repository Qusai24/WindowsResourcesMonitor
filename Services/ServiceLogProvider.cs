using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.Concurrent;
using WindowsResourceMonitor.Hubs;
using WindowsResourceMonitor.Models;

namespace WindowsResourceMonitor.Services;

/// <summary>
/// Writes structured logs to rolling daily files (logs/wrm-YYYY-MM-DD.log) and pushes
/// recent entries to DashboardState + SignalR for the live dashboard console.
/// </summary>
public sealed class ServiceLogProvider : ILoggerProvider
{
    private readonly IServiceProvider _services;
    private readonly string _logDir;
    private readonly Lock _fileLock = new();
    private readonly ConcurrentDictionary<string, ServiceLogger> _loggers = new(StringComparer.Ordinal);
    private DateOnly _lastCleanupDate = DateOnly.MinValue;

    public ServiceLogProvider(IServiceProvider services)
    {
        _services = services;
        _logDir = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(_logDir);
    }

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new ServiceLogger(name, this));

    internal void Write(LogLevel level, string category, string message)
    {
        if (level == LogLevel.None) return;

        // Avoid recursive SignalR transport noise
        if (category.StartsWith("Microsoft.AspNetCore.SignalR", StringComparison.Ordinal) ||
            category.StartsWith("Microsoft.AspNetCore.Http.Connections", StringComparison.Ordinal))
            return;

        var now = DateTimeOffset.Now;
        var shortCategory = category.Contains('.')
            ? category[(category.LastIndexOf('.') + 1)..]
            : category;

        var entry = new LogEntry(now, level.ToString(), shortCategory, message);

        // 1. Write to rolling daily file
        try
        {
            var today = DateOnly.FromDateTime(now.DateTime);
            var filePath = Path.Combine(_logDir, $"wrm-{today:yyyy-MM-dd}.log");
            var line = $"{now:yyyy-MM-dd HH:mm:ss.fff} [{ShortLevel(level)}] [{shortCategory}] {message}{Environment.NewLine}";

            lock (_fileLock)
            {
                File.AppendAllText(filePath, line);
                if (_lastCleanupDate != today)
                {
                    _lastCleanupDate = today;
                    CleanupOldLogs(today.AddDays(-7));
                }
            }
        }
        catch
        {
            // Never crash the app if disk logging fails
        }

        // 2. Push to DashboardState + SignalR (resolved lazily to avoid DI cycles)
        try
        {
            var state = _services.GetService<DashboardState>();
            if (state is null) return;

            state.AddLog(entry);

            var hub = _services.GetService<IHubContext<MonitoringHub, IMonitoringClient>>();
            if (hub is not null)
                _ = hub.Clients.All.Log(entry);
        }
        catch
        {
            // Ignore transient broadcast errors during startup/shutdown
        }
    }

    private void CleanupOldLogs(DateOnly cutoff)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(_logDir, "wrm-*.log"))
            {
                var stem = Path.GetFileNameWithoutExtension(file);
                if (stem.Length == 14 && DateOnly.TryParse(stem[4..], out var fileDate) && fileDate < cutoff)
                    File.Delete(file);
            }
        }
        catch
        {
            // Ignore locked files
        }
    }

    private static string ShortLevel(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "INF"
    };

    public void Dispose() => _loggers.Clear();

    private sealed class ServiceLogger(string category, ServiceLogProvider provider) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;

            var msg = formatter(state, exception);
            if (exception is not null)
                msg += $" | {exception.GetType().Name}: {exception.Message}";

            provider.Write(logLevel, category, msg);
        }
    }
}