using Couch.Core.Modes;
using Couch.Core.Services;
using Couch.Core.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Couch.Core.Automation;

/// <summary>Na ustálené události ovladače aktivuje mód podle nastavení.</summary>
public sealed class AutomationService : IDisposable
{
    private readonly IControllerService _controller;
    private readonly ModeService _modes;
    private readonly ISettingsStore _settings;
    private readonly ILogger _log;

    public AutomationService(IControllerService controller, ModeService modes, ISettingsStore settings, ILogger<AutomationService>? log = null)
    {
        _controller = controller;
        _modes = modes;
        _settings = settings;
        _log = (ILogger?)log ?? NullLogger.Instance;
        _controller.StateChanged += OnStateChanged;
    }

    /// <summary>Poslední spuštěná aktivace (pro testy).</summary>
    internal Task? LastActivation { get; private set; }

    private void OnStateChanged(ControllerState prev, ControllerState next)
    {
        var target = Decide(prev, next, _settings.Current.Controller);
        if (target is null)
        {
            _log.LogInformation("Ovladač {Prev} → {Next}: bez akce", prev.Connection, next.Connection);
            return;
        }
        // Už aktivní mód nespouštět, pokud se minule přepnul celý. Po neúplné aktivaci (třeba vypnutá TV) to zkusit znovu.
        var last = _modes.LastResult;
        if (_modes.ActiveMode == target && (last is null || last.Mode != target || last.Ok))
        {
            _log.LogInformation("Ovladač {Prev} → {Next}: mód {Mode} už je aktivní", prev.Connection, next.Connection, target);
            return;
        }
        _log.LogInformation("Ovladač {Prev} → {Next}: aktivuji {Mode}", prev.Connection, next.Connection, target);
        LastActivation = Task.Run(async () =>
        {
            try { await _modes.ActivateAsync(target.Value, "controller"); }
            catch (Exception ex) { _log.LogError(ex, "Automatická aktivace selhala"); }
        });
    }

    /// <summary>Který mód aktivovat při přechodu stavu, nebo null.</summary>
    public static ModeId? Decide(ControllerState prev, ControllerState next, ControllerSettings cfg)
    {
        bool wasOn = prev.Connection != ControllerConnection.None;
        bool isOn = next.Connection != ControllerConnection.None;
        bool btOnly = cfg.Connection == ConnectionFilter.BluetoothOnly;

        if (!wasOn && isOn)
        {
            if (btOnly && next.Connection != ControllerConnection.Bluetooth) return null;
            return ToMode(cfg.OnConnect);
        }
        if (wasOn && !isOn)
        {
            if (btOnly && prev.Connection != ControllerConnection.Bluetooth) return null;
            return ToMode(cfg.OnDisconnect);
        }
        // Přechod mezi kabelem a Bluetooth ovladač pořád drží připojený: nic neměnit.
        return null;
    }

    private static ModeId? ToMode(ModeChoice c) => c switch
    {
        ModeChoice.Couch => ModeId.Couch,
        ModeChoice.Desk => ModeId.Desk,
        _ => null,
    };

    public void Dispose() => _controller.StateChanged -= OnStateChanged;
}
