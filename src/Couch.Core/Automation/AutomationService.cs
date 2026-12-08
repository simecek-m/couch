using Couch.Core.Modes;
using Couch.Core.Services;
using Couch.Core.Settings;
using Couch.Devices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Couch.Core.Automation;

/// <summary>Activates a mode according to the settings when a controller (of any plugin) settles on or off.</summary>
public sealed class AutomationService : IDisposable
{
    private readonly IDeviceService _devices;
    private readonly ModeService _modes;
    private readonly ISettingsStore _settings;
    private readonly ILogger _log;

    public AutomationService(IDeviceService devices, ModeService modes, ISettingsStore settings, ILogger<AutomationService>? log = null)
    {
        _devices = devices;
        _modes = modes;
        _settings = settings;
        _log = (ILogger?)log ?? NullLogger.Instance;
        _devices.PresenceChanged += OnPresenceChanged;
    }

    /// <summary>The last started activation (for tests).</summary>
    internal Task? LastActivation { get; private set; }

    private void OnPresenceChanged(IReadOnlyList<DetectedDevice> before, IReadOnlyList<DetectedDevice> after)
    {
        var prev = ControllerState.From(before);
        var next = ControllerState.From(after);
        if (prev == next) return;
        var target = Decide(prev, next, _settings.Current.Controller);
        if (target is null)
        {
            _log.LogInformation("Controller {Prev} → {Next}: no action", prev.Connection, next.Connection);
            return;
        }
        // Don't rerun an already active mode if it switched completely last time. After an incomplete activation (say the TV was off), try again.
        var last = _modes.LastResult;
        if (_modes.ActiveMode == target && (last is null || last.Mode != target || last.Ok))
        {
            _log.LogInformation("Controller {Prev} → {Next}: mode {Mode} is already active", prev.Connection, next.Connection, target);
            return;
        }
        _log.LogInformation("Controller {Prev} → {Next}: activating {Mode}", prev.Connection, next.Connection, target);
        LastActivation = Task.Run(async () =>
        {
            try { await _modes.ActivateAsync(target.Value, "controller"); }
            catch (Exception ex) { _log.LogError(ex, "Automatic activation failed"); }
        });
    }

    /// <summary>Which mode to activate on a state transition, or null.</summary>
    public static ModeId? Decide(ControllerState prev, ControllerState next, ControllerSettings cfg)
    {
        if (!cfg.Enabled) return null;
        bool wasOn = prev.Connection != ControllerConnection.None;
        bool isOn = next.Connection != ControllerConnection.None;
        // "Bluetooth only" means wireless only: Bluetooth or the vendor's dongle, not a charging cable.
        bool btOnly = cfg.Connection == ConnectionFilter.BluetoothOnly;

        if (!wasOn && isOn)
        {
            if (btOnly && !next.IsWireless) return null;
            return ToMode(cfg.OnConnect);
        }
        if (wasOn && !isOn)
        {
            if (btOnly && !prev.IsWireless) return null;
            return ToMode(cfg.OnDisconnect);
        }
        // Switching between cable and wireless keeps the controller connected: change nothing.
        return null;
    }

    private static ModeId? ToMode(ModeChoice c) => c switch
    {
        ModeChoice.Couch => ModeId.Couch,
        ModeChoice.Desk => ModeId.Desk,
        _ => null,
    };

    public void Dispose() => _devices.PresenceChanged -= OnPresenceChanged;
}
