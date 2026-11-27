namespace WindowsResourceMonitor.Services;

/// <summary>
/// Thread-safe per-key cooldown. <see cref="TryAcquire(string, TimeSpan)"/> is an atomic
/// check-and-set, so concurrent callers can never both win the same cooldown window.
/// </summary>
public sealed class CooldownTracker(TimeProvider timeProvider)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _nextAllowed = new(StringComparer.Ordinal);

    public bool TryAcquire(string key, TimeSpan cooldown) => TryAcquire(key, cooldown, out _);

    public bool TryAcquire(string key, TimeSpan cooldown, out TimeSpan remaining)
    {
        var now = timeProvider.GetUtcNow();

        lock (_gate)
        {
            if (_nextAllowed.TryGetValue(key, out var next) && now < next)
            {
                remaining = next - now;
                return false;
            }

            _nextAllowed[key] = now + cooldown;
            remaining = TimeSpan.Zero;

            if (_nextAllowed.Count > 2048)
                Prune(now);

            return true;
        }
    }

    private void Prune(DateTimeOffset now)
    {
        foreach (var key in _nextAllowed.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList())
            _nextAllowed.Remove(key);
    }
}
