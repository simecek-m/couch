using Couch.Devices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Couch.Plugins.DualSense;

/// <summary>Sony DualSense and DualSense Edge (VID 0x054C, PID 0x0CE6 / 0x0DF2) over USB or Bluetooth.</summary>
public sealed class DualSensePlugin : IDevicePlugin, IBatteryCapability
{
    private const ushort Sony = 0x054C;
    private const ushort DualSense = 0x0CE6;
    private const ushort DualSenseEdge = 0x0DF2;
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(1.5);

    private ILogger _log = NullLogger.Instance;

    public string Id => "dualsense";
    public string Name => "Sony DualSense";

    public void Initialize(ILogger log) => _log = log;

    /// <summary>One controller; Bluetooth takes precedence over the cable.</summary>
    public IEnumerable<DetectedDevice> Detect(IReadOnlyList<HidInterface> interfaces)
    {
        DetectedDevice? usb = null;
        foreach (var hid in interfaces)
        {
            if (!hid.Is(Sony, DualSense, DualSenseEdge)) continue;
            var name = hid.ProductId == DualSenseEdge ? "DualSense Edge" : "DualSense";
            if (hid.Bluetooth) return [new DetectedDevice("controller", name, DeviceKind.Controller, DeviceConnection.Bluetooth, [hid.Path])];
            usb ??= new DetectedDevice("controller", name, DeviceKind.Controller, DeviceConnection.Usb, [hid.Path]);
        }
        return usb is null ? [] : [usb];
    }

    /// <summary>
    /// The battery state is in the input report (according to the Linux hid-playstation driver): USB report 0x01 byte 53,
    /// Bluetooth report 0x31 byte 54. Over Bluetooth the controller sends full 0x31 reports only after
    /// feature report 0x05 (calibration) is read; Steam and Windows game drivers do the same.
    /// A controller that doesn't answer gets a reading without a percent ("can't read the battery").
    /// </summary>
    public async Task<BatteryReading?> ReadBatteryAsync(DetectedDevice device, CancellationToken ct)
    {
        try
        {
            using var fs = Hid.Open(device.Paths[0], out var caps);
            if (fs is null) return new BatteryReading(null, false);
            if (device.Connection == DeviceConnection.Bluetooth && caps.FeatureLength > 0)
            {
                var feature = new byte[caps.FeatureLength];
                feature[0] = 0x05;
                Hid.GetFeature(fs, feature);
            }
            var report = await Hid.ReadUntil(fs, caps.InputLength, (r, n) => Parse(r, n) is not null, ReadTimeout, ct);
            return report is null ? new BatteryReading(null, false) : Parse(report, report.Length);
        }
        catch (IOException ex)
        {
            _log.LogDebug(ex, "Reading the DualSense battery failed");
            return new BatteryReading(null, false);
        }
    }

    internal static BatteryReading? Parse(byte[] r, int n)
    {
        int offset;
        if (r[0] == 0x01 && n >= 64) offset = 53;
        else if (r[0] == 0x31 && n >= 78) offset = 54;
        else return null;

        var status = r[offset];
        var level = status & 0x0F;
        var state = status >> 4;
        return state switch
        {
            0x0 => new(Math.Min(level * 10 + 5, 100), false), // discharging
            0x1 => new(Math.Min(level * 10 + 5, 100), true),  // charging
            0x2 => new(100, false),                           // full
            _ => null,                                        // charging error / temperature out of range
        };
    }
}
