using System.Reflection;
using System.Security.Cryptography;
using Couch.Core.Automation;
using Couch.Core.Devices;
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

/// <summary>All app services in one place; shared by the local and the LAN server.</summary>
public sealed class CouchRuntime : IDisposable
{
    public ILoggerFactory LoggerFactory { get; }
    public ISettingsStore Settings { get; }
    public IDisplayService Display { get; }
    public IAudioService Audio { get; }
    public ISteamService Steam { get; }
    public PluginManager Plugins { get; }
    public IDeviceService Devices { get; }
    public IInputService Input { get; }
    public ModeService Modes { get; }
    public AutomationService Automation { get; }
    public PairingService Pairing { get; }
    public StateHub Hub { get; }
    public LocalServer Local { get; }
    public RemoteServer Remote { get; }

    /// <summary>Token for the desktop window; the Host passes it to WebView2 at startup, it is never stored.</summary>
    public string LocalToken { get; } = DevOptions.LocalToken ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public string Version { get; } =
        typeof(CouchRuntime).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    /// <summary>Release date (yyyy-MM-dd) from the publish, null in a dev build.</summary>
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
        // PC messages in the language from the settings; a change applies right away (next messages, tray).
        Texts.Current = Settings.Current.Language;
        Settings.Changed += () => Texts.Current = Settings.Current.Language;

        Display = Track(new DisplayService(Settings, loggerFactory.CreateLogger<DisplayService>()));
        Audio = Track(new AudioService(Settings, loggerFactory.CreateLogger<AudioService>()));
        Steam = Track(new SteamService(loggerFactory.CreateLogger<SteamService>()));
        // Device plugins: the built-in ones (on unless turned off) and community ones from %APPDATA%\Couch\plugins
        // (loaded only once enabled in the settings).
        Plugins = Track(new PluginManager(Path.Combine(dir, "plugins"),
            [typeof(Couch.Plugins.DualSense.DualSensePlugin).Assembly, typeof(Couch.Plugins.HyperX.HyperXCloudPlugin).Assembly],
            Settings, loggerFactory));
        var hid = Track(new HidWatcher(loggerFactory.CreateLogger<HidWatcher>()));
        var devices = Track(new DeviceService(Plugins.Active, hid, loggerFactory.CreateLogger<DeviceService>()));
        Plugins.ActiveChanged += devices.SetPlugins;
        Devices = devices;
        Input = new InputService(loggerFactory.CreateLogger<InputService>());
        Modes = new ModeService(Settings, Display, Audio, Steam, log: loggerFactory.CreateLogger<ModeService>());
        Automation = Track(new AutomationService(Devices, Modes, Settings, loggerFactory.CreateLogger<AutomationService>()));
        Pairing = new PairingService(Settings, log: loggerFactory.CreateLogger<PairingService>());

        Hub = Track(new StateHub(this, loggerFactory.CreateLogger<StateHub>()));
        Local = new LocalServer(this);
        Remote = new RemoteServer(this);

        // Every state change is broadcast to all clients (coalesced, see StateHub).
        Modes.Changed += Hub.NotifyChanged;
        Settings.Changed += Hub.NotifyChanged;
        Steam.Changed += Hub.NotifyChanged;
        Audio.VolumeChanged += Hub.NotifyChanged;
        Audio.DevicesChanged += Hub.NotifyChanged;
        Display.Changed += Hub.NotifyChanged;
        Devices.Changed += Hub.NotifyChanged;
        Plugins.Changed += Hub.NotifyChanged;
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

    /// <summary>Reacts to changes in system settings: autostart, the phone server, the port.</summary>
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
                    _log.LogError(ex, "Switching the phone server failed");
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
            try { d.Dispose(); } catch (Exception ex) { _log.LogWarning(ex, "Disposing {Type} failed", d.GetType().Name); }
        }
    }
}
