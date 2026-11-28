using System.Reflection;
using System.Security.Cryptography;
using Couch.Core.Automation;
using Couch.Core.Localization;
using Couch.Core.Modes;
using Couch.Core.Pairing;
using Couch.Core.Services;
using Couch.Core.Settings;
using Couch.Core.Windows;
using Couch.Host.Platform;
using Couch.Host.Web;
using Microsoft.Extensions.Logging;

namespace Couch.Host;

/// <summary>Všechny služby aplikace na jednom místě; sdílí je lokální i LAN server.</summary>
public sealed class CouchRuntime : IDisposable
{
    public ILoggerFactory LoggerFactory { get; }
    public ISettingsStore Settings { get; }
    public IDisplayService Display { get; }
    public IAudioService Audio { get; }
    public ISteamService Steam { get; }
    public IControllerService Controller { get; }
    public IBatteryService Batteries { get; }
    public IInputService Input { get; }
    public ModeService Modes { get; }
    public AutomationService Automation { get; }
    public PairingService Pairing { get; }
    public StateHub Hub { get; }
    public LocalServer Local { get; }
    public RemoteServer Remote { get; }

    /// <summary>Token pro desktopové okno; Host ho předá WebView2 při startu, nikam se neukládá.</summary>
    public string LocalToken { get; } = DevOptions.LocalToken ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public string Version { get; } =
        typeof(CouchRuntime).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    /// <summary>Datum vydání (yyyy-MM-dd) z publikace, ve vývojovém buildu null.</summary>
    public string? ReleaseDate { get; } =
        typeof(CouchRuntime).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "ReleaseDate")?.Value;

    public string HostName { get; } = Environment.MachineName.ToLowerInvariant();

    private readonly ILogger _log;
    private readonly List<IDisposable> _disposables = [];

    public CouchRuntime(ILoggerFactory loggerFactory)
    {
        LoggerFactory = loggerFactory;
        _log = loggerFactory.CreateLogger<CouchRuntime>();

        var dir = SettingsStore.DefaultDirectory;
        Settings = new SettingsStore(Path.Combine(dir, "settings.json"), loggerFactory.CreateLogger<SettingsStore>());
        // Hlášky z PC v jazyce z nastavení; změna se projeví hned (další hlášky, lišta).
        Texts.Current = Settings.Current.Language;
        Settings.Changed += () => Texts.Current = Settings.Current.Language;

        Display = Track(new DisplayService(Settings, loggerFactory.CreateLogger<DisplayService>()));
        Audio = Track(new AudioService(Settings, loggerFactory.CreateLogger<AudioService>()));
        Steam = Track(new SteamService(loggerFactory.CreateLogger<SteamService>()));
        Controller = Track(new ControllerService(loggerFactory.CreateLogger<ControllerService>()));
        Batteries = Track(new BatteryService(Controller, loggerFactory.CreateLogger<BatteryService>()));
        Input = new InputService(loggerFactory.CreateLogger<InputService>());
        Modes = new ModeService(Settings, Display, Audio, Steam, log: loggerFactory.CreateLogger<ModeService>());
        Automation = Track(new AutomationService(Controller, Modes, Settings, loggerFactory.CreateLogger<AutomationService>()));
        Pairing = new PairingService(Settings, log: loggerFactory.CreateLogger<PairingService>());

        Hub = Track(new StateHub(this, loggerFactory.CreateLogger<StateHub>()));
        Local = new LocalServer(this);
        Remote = new RemoteServer(this);

        // Každá změna stavu se rozešle všem klientům (sloučeně, viz StateHub).
        Modes.Changed += Hub.NotifyChanged;
        Settings.Changed += Hub.NotifyChanged;
        Steam.Changed += Hub.NotifyChanged;
        Audio.VolumeChanged += Hub.NotifyChanged;
        Audio.DevicesChanged += Hub.NotifyChanged;
        Display.Changed += Hub.NotifyChanged;
        Controller.StateChanged += (_, _) => Hub.NotifyChanged();
        Batteries.Changed += Hub.NotifyChanged;
        Pairing.Changed += Hub.NotifyChanged;
        Pairing.DevicesChanged += Hub.NotifyChanged;
        Pairing.DeviceRemoved += id => Hub.DisconnectDevice(id);
        Remote.Changed += Hub.NotifyChanged;
    }

    private T Track<T>(T item) where T : IDisposable
    {
        _disposables.Add(item);
        return item;
    }

    public async Task StartAsync()
    {
        await Local.StartAsync();
        var s = Settings.Current;
        Autostart.Apply(s.System.Autostart, _log);
        if (s.System.RemoteControl)
            await Remote.StartAsync(s.Server.Port, ensureFirewall: !DevOptions.SkipFirewall && !Firewall.RuleExists());
        _lastSystem = (s.System.Autostart, s.System.RemoteControl, s.Server.Port);
        Settings.Changed += OnSettingsChanged;
    }

    private (bool Autostart, bool Remote, int Port) _lastSystem;

    /// <summary>Reakce na změny systémového nastavení: autostart, server pro telefon, port.</summary>
    private void OnSettingsChanged()
    {
        var s = Settings.Current;
        (bool Autostart, bool Remote, int Port) now = (s.System.Autostart, s.System.RemoteControl, s.Server.Port);
        var prev = _lastSystem;
        if (now == prev) return;
        _lastSystem = now;

        if (now.Autostart != prev.Autostart) Autostart.Apply(now.Autostart, _log);

        if (now.Remote != prev.Remote || (now.Remote && now.Port != prev.Port))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    if (now.Remote)
                    {
                        await Remote.StopAsync();
                        await Remote.StartAsync(now.Port, ensureFirewall: true);
                    }
                    else
                    {
                        Pairing.Cancel();
                        await Remote.StopAsync();
                        if (!DevOptions.SkipFirewall) await Firewall.RemoveAsync(_log);
                    }
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Přepnutí serveru pro telefon selhalo");
                }
            });
        }
    }

    public async Task StopAsync()
    {
        await Remote.StopAsync();
        await Local.StopAsync();
    }

    public void Dispose()
    {
        foreach (var d in Enumerable.Reverse(_disposables))
        {
            try { d.Dispose(); } catch (Exception ex) { _log.LogWarning(ex, "Uvolnění {Type} selhalo", d.GetType().Name); }
        }
    }
}
