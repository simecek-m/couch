namespace Couch.Core.Devices;

/// <summary>
/// Debounces a state. Bluetooth usually connects and disconnects several times while a device turns on,
/// so a change is reported only once the raw state stays unchanged for the whole <see cref="Delay"/>.
/// </summary>
public sealed class StableStateTracker<T> : IDisposable where T : notnull
{
    public static readonly TimeSpan DefaultDelay = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _time;
    private readonly IEqualityComparer<T> _comparer;
    private readonly object _gate = new();
    private readonly ITimer _timer;
    private T _raw;
    private T _stable;

    public StableStateTracker(T initial, TimeProvider? time = null, TimeSpan? delay = null, IEqualityComparer<T>? comparer = null)
    {
        _time = time ?? TimeProvider.System;
        _comparer = comparer ?? EqualityComparer<T>.Default;
        Delay = delay ?? DefaultDelay;
        _raw = _stable = initial;
        _timer = _time.CreateTimer(_ => Fire(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public TimeSpan Delay { get; }

    public T Stable { get { lock (_gate) return _stable; } }

    /// <summary>A settled change (previous, new).</summary>
    public event Action<T, T>? StableChanged;

    public void Observe(T raw)
    {
        lock (_gate)
        {
            _raw = raw;
            _timer.Change(Delay, Timeout.InfiniteTimeSpan);
        }
    }

    private void Fire()
    {
        T prev, next;
        lock (_gate)
        {
            if (_comparer.Equals(_raw, _stable)) return;
            prev = _stable;
            next = _raw;
            _stable = _raw;
        }
        StableChanged?.Invoke(prev, next);
    }

    public void Dispose() => _timer.Dispose();
}
