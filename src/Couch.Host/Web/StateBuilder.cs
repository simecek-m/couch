using Couch.Core.Modes;
using Couch.Core.Services;
using Couch.Core.Settings;

namespace Couch.Host.Web;

/// <summary>App state for clients. The phone gets only a subset without settings and pairing (device batteries included).</summary>
public static class StateBuilder
{
    public static object Desktop(CouchRuntime rt)
    {
        var s = rt.Settings.Current;
        var connected = rt.Hub.ConnectedDevices();
        var pairing = rt.Pairing.Snapshot();
        return new
        {
            host = rt.HostName,
            version = rt.Version,
            releaseDate = rt.ReleaseDate,
            activeMode = s.ActiveMode,
            activating = rt.Modes.IsActivating,
            activatingMode = rt.Modes.ActivatingMode,
            lastResult = Result(rt.Modes.LastResult),
            modes = s.Modes,
            controller = Controller(rt.Controller.Current),
            batteries = Batteries(rt),
            steam = rt.Steam.GetState(),
            volume = rt.Audio.GetVolume(),
            audio = Audio(rt),
            appearance = s.Appearance,
            language = s.Language,
            settings = new { controller = s.Controller, system = s.System, server = s.Server, devices = s.Devices },
            remote = new
            {
                running = rt.Remote.IsRunning,
                port = rt.Remote.Port,
                address = rt.Remote.Address,
                error = rt.Remote.Error,
            },
            phones = s.Phones.Select(p => new { id = p.Id, name = p.Name, pairedAt = p.PairedAt, lastSeen = p.LastSeen, connected = connected.Contains(p.Id) }),
            pairing = new
            {
                active = pairing.Active,
                expiresAt = pairing.ExpiresAt,
                claim = pairing.Claim is { } c ? new { id = c.Id, name = c.Name, code = c.Code, expiresAt = c.ExpiresAt } : null,
                completedName = pairing.CompletedName,
            },
        };
    }

    public static object Phone(CouchRuntime rt)
    {
        var s = rt.Settings.Current;
        return new
        {
            host = rt.HostName,
            activeMode = s.ActiveMode,
            activating = rt.Modes.IsActivating,
            activatingMode = rt.Modes.ActivatingMode,
            lastResult = Result(rt.Modes.LastResult),
            modes = s.Modes,
            steam = rt.Steam.GetState(),
            volume = rt.Audio.GetVolume(),
            audio = Audio(rt),
            controller = Controller(rt.Controller.Current),
            batteries = Batteries(rt),
            appearance = s.Appearance,
            language = s.Language,
        };
    }

    public static object Hardware(CouchRuntime rt) => new
    {
        displays = rt.Display.GetDisplays().Select(d => new { path = d.Path, name = d.Name, active = d.Active, isMonitor = d.IsMonitor, isTv = d.IsTv }),
        audio = rt.Audio.GetOutputs().Select(a => new { id = a.Id, name = a.Name, isDefault = a.IsDefault, isHeadphones = a.IsHeadphones, isTv = a.IsTv }),
    };

    public static object? Result(ActivationResult? r) => r is null ? null : new
    {
        mode = r.Mode,
        source = r.Source,
        at = r.At,
        ok = r.Ok,
        steps = r.Steps.Select(x => new { step = x.Step, status = x.Status, message = x.Message }),
    };

    private static object Batteries(CouchRuntime rt) =>
        rt.Batteries.Current.Select(b => new { kind = b.Kind, name = b.Name, percent = b.Percent, charging = b.Charging }).ToArray();

    /// <summary>Which role the default output has (null = neither) and which roles are connected.</summary>
    private static object Audio(CouchRuntime rt)
    {
        var outputs = rt.Audio.GetOutputs();
        var current = outputs.FirstOrDefault(o => o.IsDefault);
        AudioTarget? role = current is null ? null : current.IsTv ? AudioTarget.Tv : current.IsHeadphones ? AudioTarget.Headphones : null;
        return new { output = role, headphones = outputs.Any(o => o.IsHeadphones), tv = outputs.Any(o => o.IsTv) };
    }

    private static object Controller(ControllerState c) => new { connection = c.Connection, name = c.Name };
}
