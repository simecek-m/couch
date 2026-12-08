using Microsoft.Extensions.Logging;

namespace Couch.Devices;

public enum DeviceKind { Controller, Headset, Mouse, Keyboard, Other }

/// <summary>How the device reaches the PC. Wireless = the vendor's own USB dongle.</summary>
public enum DeviceConnection { Usb, Bluetooth, Wireless }

/// <summary>
/// A device plugin. A plugin is a folder with <c>plugin.json</c> and an assembly; Couch loads it at runtime once the user
/// enables it, and creates the public implementation whose <see cref="Id"/> matches the manifest (it needs a public
/// parameterless constructor). Optional features are separate interfaces the plugin class also implements, such as
/// <see cref="IBatteryCapability"/>; the UI shows only those.
/// </summary>
public interface IDevicePlugin
{
    /// <summary>Stable, lowercase, unique among plugins (e.g. "dualsense"); the same as in plugin.json, part of device ids.</summary>
    string Id { get; }

    /// <summary>Human-readable name for logs (e.g. "Sony DualSense").</summary>
    string Name { get; }

    /// <summary>Called once after loading, before any other call.</summary>
    void Initialize(ILogger log) { }

    /// <summary>
    /// Finds this plugin's devices among all present HID interfaces. Called after every HID arrival or removal, on a
    /// background thread; keep it fast and free of I/O where the path is enough. One physical device = one result.
    /// </summary>
    IEnumerable<DetectedDevice> Detect(IReadOnlyList<HidInterface> interfaces);
}

/// <summary>Reads the battery of a detected device.</summary>
public interface IBatteryCapability
{
    /// <summary>
    /// The battery state, a reading with a null percent when the device doesn't answer (off, out of range), or null
    /// when there's nothing to show. Called about once a minute and after the device connects; should time out on its own.
    /// </summary>
    Task<BatteryReading?> ReadBatteryAsync(DetectedDevice device, CancellationToken ct);
}

public sealed record BatteryReading(int? Percent, bool Charging);

/// <summary>A device a plugin recognized.</summary>
/// <param name="Key">Unique within the plugin, stable while the device stays connected (e.g. "dualsense").</param>
/// <param name="Name">Shown in the UI (e.g. "DualSense Edge").</param>
/// <param name="Paths">The device's HID interfaces the plugin needs later; not part of equality.</param>
public sealed record DetectedDevice(string Key, string Name, DeviceKind Kind, DeviceConnection Connection, IReadOnlyList<string> Paths)
{
    /// <summary>Filled in by Couch.</summary>
    public string PluginId { get; init; } = "";

    /// <summary>Unique across plugins: "plugin/key".</summary>
    public string Id => $"{PluginId}/{Key}";

    public bool Equals(DetectedDevice? other) =>
        other is not null && PluginId == other.PluginId && Key == other.Key && Name == other.Name
        && Kind == other.Kind && Connection == other.Connection;

    public override int GetHashCode() => HashCode.Combine(PluginId, Key, Name, Kind, Connection);
}
