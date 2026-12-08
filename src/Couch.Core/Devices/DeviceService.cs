using Couch.Core.Services;
using Couch.Devices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Couch.Core.Devices;

/// <summary>
/// Runs the device plugins: after every HID change asks each plugin which of its devices are present (debounced, see
/// <see cref="StableStateTracker{T}"/>), and reads batteries once a minute and right after the devices change.
/// Devices don't report battery changes by themselves and Windows has no notification for them.
/// A failing plugin is logged and skipped; it never stops the others.
/// </summary>
public sealed class DeviceService : IDeviceService, IDisposable
{
    public static readonly TimeSpan BatteryInterval = TimeSpan.FromMinutes(1);

    private IReadOnlyList<IDevicePlugin> _plugins;
    private readonly IHidSource _hid;
    private readonly ILogger _log;
    private readonly StableStateTracker<IReadOnlyList<DetectedDevice>> _tracker;
    private readonly ITimer _batteryTimer;
    private readonly object _gate = new();
    private Dictionary<string, BatteryReading?> _batteries = [];
    private IReadOnlyList<DeviceStatus> _devices = [];
    private bool _reading, _again;

    public event Action<IReadOnlyList<DetectedDevice>, IReadOnlyList<DetectedDevice>>? PresenceChanged;
    public event Action? Changed;

    public DeviceService(IReadOnlyList<IDevicePlugin> plugins, IHidSource hid, ILogger<DeviceService>? log = null,
        TimeProvider? time = null, TimeSpan? debounce = null)
    {
        _plugins = plugins;
        _hid = hid;
        _log = (ILogger?)log ?? NullLogger.Instance;
        time ??= TimeProvider.System;

        _tracker = new StableStateTracker<IReadOnlyList<DetectedDevice>>(Detect(), time, debounce, new ListComparer());
        _tracker.StableChanged += OnStableChanged;
        _log.LogInformation("Devices at startup: {Devices}", Describe(_tracker.Stable));
        Rebuild();

        _hid.Changed += OnHidChanged;
        _batteryTimer = time.CreateTimer(_ => KickBatteries(), null, TimeSpan.FromSeconds(1), BatteryInterval);
    }

    public IReadOnlyList<DetectedDevice> Present => _tracker.Stable;

    public IReadOnlyList<DeviceStatus> Devices { get { lock (_gate) return _devices; } }

    /// <summary>Replaces the plugins (one was enabled, disabled or reloaded); their devices settle as after a HID change.</summary>
    public void SetPlugins(IReadOnlyList<IDevicePlugin> plugins)
    {
        lock (_gate) _plugins = plugins;
        OnHidChanged();
    }

    /// <summary>The last started battery refresh (for tests).</summary>
    internal Task? LastRefresh { get; private set; }

    private void OnHidChanged()
    {
        try { _tracker.Observe(Detect()); }
        catch (Exception ex) { _log.LogError(ex, "Listing HID devices failed"); }
    }

    private void OnStableChanged(IReadOnlyList<DetectedDevice> prev, IReadOnlyList<DetectedDevice> next)
    {
        _log.LogInformation("Devices: {Prev} → {Next}", Describe(prev), Describe(next));
        // A device that left forgets its battery, so it doesn't show a stale value when it comes back.
        lock (_gate)
            _batteries = _batteries.Where(b => next.Any(d => d.Id == b.Key)).ToDictionary();
        Rebuild();
        PresenceChanged?.Invoke(prev, next);
        Changed?.Invoke();
        KickBatteries();
    }

    /// <summary>Every plugin's devices, sorted by id so the order doesn't depend on HID enumeration.</summary>
    internal IReadOnlyList<DetectedDevice> Detect()
    {
        var hid = _hid.Enumerate();
        var found = new List<DetectedDevice>();
        IReadOnlyList<IDevicePlugin> plugins;
        lock (_gate) plugins = _plugins;
        foreach (var plugin in plugins)
        {
            try
            {
                found.AddRange(plugin.Detect(hid).Select(d => d with { PluginId = plugin.Id }));
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Plugin {Plugin} failed to detect devices", plugin.Id);
            }
        }
        return found.DistinctBy(d => d.Id).OrderBy(d => d.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>Starts a refresh; one requested while another runs follows right after it (the devices may have changed).</summary>
    private void KickBatteries()
    {
        lock (_gate)
        {
            if (_reading)
            {
                _again = true;
                return;
            }
            _reading = true;
            LastRefresh = Task.Run(async () =>
            {
                while (true)
                {
                    try { await RefreshBatteriesAsync(); }
                    catch (Exception ex) { _log.LogWarning(ex, "Reading batteries failed"); }
                    lock (_gate)
                    {
                        if (!_again)
                        {
                            _reading = false;
                            return;
                        }
                        _again = false;
                    }
                }
            });
        }
    }

    private async Task RefreshBatteriesAsync()
    {
        var readings = new Dictionary<string, BatteryReading?>();
        IReadOnlyList<IDevicePlugin> plugins;
        lock (_gate) plugins = _plugins;
        foreach (var device in Present)
        {
            if (plugins.FirstOrDefault(p => p.Id == device.PluginId) is not IBatteryCapability battery) continue;
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                readings[device.Id] = await battery.ReadBatteryAsync(device, cts.Token);
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Plugin {Plugin} failed to read the battery of {Device}", device.PluginId, device.Name);
                readings[device.Id] = new BatteryReading(null, false);
            }
        }

        lock (_gate)
        {
            if (readings.Count == _batteries.Count && readings.All(r => _batteries.TryGetValue(r.Key, out var b) && b == r.Value)) return;
            _batteries = readings;
        }
        _log.LogInformation("Batteries: {Batteries}", string.Join(", ", readings.Select(r =>
            $"{r.Key} {r.Value?.Percent?.ToString() ?? "?"} %{(r.Value?.Charging == true ? " charging" : "")}")));
        Rebuild();
        Changed?.Invoke();
    }

    private void Rebuild()
    {
        lock (_gate)
            _devices = _tracker.Stable.Select(d => new DeviceStatus(d, _batteries.GetValueOrDefault(d.Id))).ToList();
    }

    private static string Describe(IReadOnlyList<DetectedDevice> devices) =>
        devices.Count == 0 ? "none" : string.Join(", ", devices.Select(d => $"{d.Name} ({d.Connection})"));

    public void Dispose()
    {
        _hid.Changed -= OnHidChanged;
        _batteryTimer.Dispose();
        _tracker.Dispose();
    }

    private sealed class ListComparer : IEqualityComparer<IReadOnlyList<DetectedDevice>>
    {
        public bool Equals(IReadOnlyList<DetectedDevice>? x, IReadOnlyList<DetectedDevice>? y) =>
            ReferenceEquals(x, y) || (x is not null && y is not null && x.SequenceEqual(y));

        public int GetHashCode(IReadOnlyList<DetectedDevice> obj) => obj.Count;
    }
}
