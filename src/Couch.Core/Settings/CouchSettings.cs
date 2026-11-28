using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Couch.Core.Settings;

public enum ModeId { Couch, Desk }

public enum DisplayTarget { Monitor, Tv, Both }

public enum AudioTarget { Headphones, Tv }

/// <summary>Co udělat se Steamem: nechat být (v UI „Ignorovat“), spustit v okně nebo v Big Picture, nebo ukončit.</summary>
public enum SteamAction { Keep, Window, BigPicture, Close }

/// <summary>Co udělat při změně stavu ovladače.</summary>
public enum ModeChoice { Couch, Desk, None }

public enum ConnectionFilter { BluetoothOnly, Any }

/// <summary>Tmavý, světlý, nebo podle systému (Windows u PC, telefon u telefonu).</summary>
public enum ThemeMode { Dark, Light, System }

/// <summary>Barva zvýraznění; každá má odstín pro tmavý i světlý režim (styles.css).</summary>
public enum ThemeColor { Pink, Orange, Yellow, Green, Teal, Blue, Violet, Coral }

/// <summary>Jazyk rozhraní i hlášek z PC, stejný na PC i v telefonu.</summary>
public enum AppLanguage { Cs, En }

public sealed class ModeConfig
{
    public DisplayTarget Display { get; set; }
    public AudioTarget Audio { get; set; }
    public SteamAction Steam { get; set; }
}

public sealed class ControllerSettings
{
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

/// <summary>Přiřazení skutečných zařízení k rolím. Prázdné = automatické rozpoznání.</summary>
public sealed class DeviceAssignments
{
    /// <summary>Cesta monitoru z CCD (monitorDevicePath), stabilní mezi restarty.</summary>
    public string? MonitorPath { get; set; }
    public string? TvPath { get; set; }
    /// <summary>ID zvukového zařízení z Core Audio.</summary>
    public string? HeadphonesAudioId { get; set; }
    public string? TvAudioId { get; set; }
}

public sealed class PairedPhone
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>SHA-256 tokenu zařízení, hex. Samotný token se na PC neukládá.</summary>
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

    /// <summary>Výchozí podle jazyka Windows (nové nastavení nebo starší soubor bez jazyka), pak už jen volba uživatele.</summary>
    public AppLanguage Language { get; set; } = DefaultLanguage();

    public DeviceAssignments Devices { get; set; } = new();

    public List<PairedPhone> Phones { get; set; } = [];

    public static Dictionary<ModeId, ModeConfig> DefaultModes() => new()
    {
        [ModeId.Couch] = new ModeConfig { Display = DisplayTarget.Tv, Audio = AudioTarget.Headphones, Steam = SteamAction.BigPicture },
        [ModeId.Desk] = new ModeConfig { Display = DisplayTarget.Monitor, Audio = AudioTarget.Headphones, Steam = SteamAction.Window },
    };

    public static AppLanguage DefaultLanguage() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "cs" ? AppLanguage.Cs : AppLanguage.En;

    public ModeConfig GetMode(ModeId id) => Modes.TryGetValue(id, out var m) ? m : DefaultModes()[id];

    /// <summary>Doplní chybějící části (starší nebo ručně upravený soubor).</summary>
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
        SchemaVersion = CurrentSchemaVersion;
    }

    public CouchSettings Clone() =>
        JsonSerializer.Deserialize<CouchSettings>(JsonSerializer.Serialize(this, CouchJson.Options), CouchJson.Options)!;
}

public static class CouchJson
{
    /// <summary>Formát souboru s nastavením i API: camelCase, výčty jako řetězce.</summary>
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
