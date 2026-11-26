using Couch.Core.Services;

namespace Couch.Core.Controller;

/// <summary>
/// Debounce stavu ovladače. Bluetooth se při zapínání obvykle několikrát připojí a odpojí,
/// proto se změna ohlásí, až když syrový stav vydrží beze změny po celou dobu <see cref="Delay"/>.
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

    /// <summary>Ustálená změna (předchozí, nový).</summary>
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
