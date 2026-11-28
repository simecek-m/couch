using Couch.Core.Services;

namespace Couch.Core.Controller;

/// <summary>
/// Debounces the controller state. Bluetooth usually connects and disconnects several times while turning on,
/// so a change is reported only once the raw state stays unchanged for the whole <see cref="Delay"/>.
/// </summary>
public sealed class ControllerStateTracker : IDisposable
{
    public static readonly TimeSpan DefaultDelay = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly ITimer _timer;
    private ControllerState _raw;
    private ControllerState _stable;

    public ControllerStateTracker(ControllerState initial, TimeProvider? time = null, TimeSpan? delay = null)
    {
        _time = time ?? TimeProvider.System;
        Delay = delay ?? DefaultDelay;
        _raw = _stable = initial;
        _timer = _time.CreateTimer(_ => Fire(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public TimeSpan Delay { get; }

    public ControllerState Stable { get { lock (_gate) return _stable; } }

    /// <summary>A settled change (previous, new).</summary>
    public event Action<ControllerState, ControllerState>? StableChanged;

    public void Observe(ControllerState raw)
    {
        lock (_gate)
        {
            _raw = raw;
            _timer.Change(Delay, Timeout.InfiniteTimeSpan);
        }
    }

    private void Fire()
    {
        ControllerState prev, next;
        lock (_gate)
        {
            if (_raw == _stable) return;
            prev = _stable;
            next = _raw;
            _stable = _raw;
        }
        StableChanged?.Invoke(prev, next);
    }

    public void Dispose() => _timer.Dispose();
}
