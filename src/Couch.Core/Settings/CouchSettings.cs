using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Couch.Core.Settings;

public enum ModeId { Couch, Desk }

public enum DisplayTarget { Monitor, Tv, Both }

public enum AudioTarget { Headphones, Tv }

/// <summary>What to do with Steam: leave it alone ("Ignore" in the UI), start it in a window or in Big Picture, or quit it.</summary>
public enum SteamAction { Keep, Window, BigPicture, Close }

/// <summary>What to do when the controller state changes.</summary>
public enum ModeChoice { Couch, Desk, None }

public enum ConnectionFilter { BluetoothOnly, Any }

/// <summary>Dark, light, or following the system (Windows on the PC, the phone on the phone).</summary>
public enum ThemeMode { Dark, Light, System }

/// <summary>Accent color; each has a shade for both dark and light mode (styles.css).</summary>
public enum ThemeColor { Pink, Orange, Yellow, Green, Teal, Blue, Violet, Coral }

/// <summary>Language of the UI and of messages from the PC, the same on the PC and the phone.</summary>
public enum AppLanguage { Cs, En }

public sealed class ModeConfig
{
    public DisplayTarget Display { get; set; }
    public AudioTarget Audio { get; set; }
    public SteamAction Steam { get; set; }
}

public sealed class ControllerSettings
{
    /// <summary>Whether Couch reacts to the controller at all. Off = presets switch only by hand.</summary>
    public bool Enabled { get; set; } = true;
    public ModeChoice OnConnect { get; set; } = ModeChoice.Couch;
    public ModeChoice OnDisconnect { get; set; } = ModeChoice.Desk;
    public ConnectionFilter Connection { get; set; } = ConnectionFilter.BluetoothOnly;
}

public sealed class SystemSettings
{
    public bool Autostart { get; set; } = true;
    public bool RemoteControl { get; set; }
}

public sealed class AppearanceSettings
{
    public ThemeMode Mode { get; set; } = ThemeMode.Dark;
    public ThemeColor Color { get; set; } = ThemeColor.Pink;
}

public sealed class ServerSettings
{
    public int Port { get; set; } = 47900;
}

/// <summary>Assignment of real devices to roles. Empty = automatic detection.</summary>
public sealed class DeviceAssignments
{
    /// <summary>Monitor path from CCD (monitorDevicePath), stable across restarts.</summary>
    public string? MonitorPath { get; set; }
    public string? TvPath { get; set; }
    /// <summary>Audio device ID from Core Audio.</summary>
    public string? HeadphonesAudioId { get; set; }
    public string? TvAudioId { get; set; }
}

/// <summary>Device plugins the user enabled (manifest ids). A plugin runs code inside Couch, so none is on by default.</summary>
public sealed class PluginSettings
{
    /// <summary>Community plugins the user turned on (they are off by default).</summary>
    public List<string> Enabled { get; set; } = [];

    /// <summary>Built-in plugins the user turned off (they are on by default).</summary>
    public List<string> Disabled { get; set; } = [];

    public void Normalize()
    {
        Enabled = Clean(Enabled);
        Disabled = Clean(Disabled);
    }

    private static List<string> Clean(List<string>? ids) => (ids ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
}

public sealed class PairedPhone
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>SHA-256 of the device token, hex. The token itself is never stored on the PC.</summary>
    public string TokenHash { get; set; } = "";
    public DateTimeOffset PairedAt { get; set; }
    public DateTimeOffset? LastSeen { get; set; }
}

public sealed class CouchSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public Dictionary<ModeId, ModeConfig> Modes { get; set; } = DefaultModes();

    public ModeId? ActiveMode { get; set; }

    public ControllerSettings Controller { get; set; } = new();

    public SystemSettings System { get; set; } = new();

    public ServerSettings Server { get; set; } = new();

    public AppearanceSettings Appearance { get; set; } = new();

    /// <summary>Defaults to the Windows language (new settings or an older file without a language), then only the user's choice.</summary>
    public AppLanguage Language { get; set; } = DefaultLanguage();

    public DeviceAssignments Devices { get; set; } = new();

    public List<PairedPhone> Phones { get; set; } = [];

    public PluginSettings Plugins { get; set; } = new();

    public static Dictionary<ModeId, ModeConfig> DefaultModes() => new()
    {
        [ModeId.Couch] = new ModeConfig { Display = DisplayTarget.Tv, Audio = AudioTarget.Headphones, Steam = SteamAction.BigPicture },
        [ModeId.Desk] = new ModeConfig { Display = DisplayTarget.Monitor, Audio = AudioTarget.Headphones, Steam = SteamAction.Window },
    };

    public static AppLanguage DefaultLanguage() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "cs" ? AppLanguage.Cs : AppLanguage.En;

    public ModeConfig GetMode(ModeId id) => Modes.TryGetValue(id, out var m) ? m : DefaultModes()[id];

    /// <summary>Fills in missing parts (an older or hand-edited file).</summary>
    public void Normalize()
    {
        Modes ??= DefaultModes();
        foreach (var (id, def) in DefaultModes())
            Modes.TryAdd(id, def);
        Controller ??= new();
        System ??= new();
        Server ??= new();
        if (Server.Port is < 1024 or > 65535) Server.Port = 47900;
        Appearance ??= new();
        if (!Enum.IsDefined(Appearance.Mode)) Appearance.Mode = ThemeMode.Dark;
        if (!Enum.IsDefined(Appearance.Color)) Appearance.Color = ThemeColor.Pink;
        if (!Enum.IsDefined(Language)) Language = DefaultLanguage();
        Devices ??= new();
        Phones ??= [];
        Plugins ??= new();
        Plugins.Normalize();
        SchemaVersion = CurrentSchemaVersion;
    }

    public CouchSettings Clone() =>
        JsonSerializer.Deserialize<CouchSettings>(JsonSerializer.Serialize(this, CouchJson.Options), CouchJson.Options)!;
}

public static class CouchJson
{
    /// <summary>Format of the settings file and the API: camelCase, enums as strings.</summary>
    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return o;
    }

    public static void Configure(JsonSerializerOptions o)
    {
        o.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    }
}
