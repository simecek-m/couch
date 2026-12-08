using Couch.Devices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Couch.Plugins.HyperX;

/// <summary>
/// HyperX Cloud III S Wireless through its USB dongle 03F0:02CC (or 06BE). The dongle is present even with the
/// headset off; the battery query then gets no answer and the UI shows the headset as off.
/// </summary>
public sealed class HyperXCloudPlugin : IDevicePlugin, IBatteryCapability
{
    private const ushort Hp = 0x03F0;
    private static readonly ushort[] Dongles = [0x02CC, 0x06BE];
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(1.5);
    public const string HeadsetName = "HyperX Cloud III S";

    private ILogger _log = NullLogger.Instance;

    public string Id => "hyperx";
    public string Name => "HyperX Cloud III S Wireless";

    public void Initialize(ILogger log) => _log = log;

    public IEnumerable<DetectedDevice> Detect(IReadOnlyList<HidInterface> interfaces)
    {
        var paths = interfaces.Where(IsDongleControl).Select(h => h.Path).ToList();
        return paths.Count == 0 ? [] : [new DetectedDevice("cloud3s", HeadsetName, DeviceKind.Headset, DeviceConnection.Wireless, paths)];
    }

    /// <summary>Interface 3 of the dongle carries the vendor collection the queries go to.</summary>
    internal static bool IsDongleControl(HidInterface hid) => hid.Is(Hp, Dongles) && hid.Interface == 3;

    /// <summary>
    /// Interface 3, the collection with usage page 0x01C0. The query is the output report
    /// <c>0C 02 03 01 00 &lt;cmd&gt;</c> padded with zeros; the response is input report 0x0C with the command in byte 5
    /// and the value in byte 6. Command 0x06 = battery in %, 0x48 = charging (0 = not charging).
    /// Verified on a real dongle: response 0C 02 03 01 00 06 1C 0E B1 = 28 % (3761 mV).
    /// </summary>
    public async Task<BatteryReading?> ReadBatteryAsync(DetectedDevice device, CancellationToken ct)
    {
        foreach (var path in device.Paths)
        {
            using var fs = Hid.Open(path, out var caps);
            if (fs is null || caps.UsagePage != 0x01C0 || caps.OutputLength < 6) continue;

            var percent = await Query(fs, caps, 0x06, ct);
            if (percent is null || percent > 100) return new BatteryReading(null, false); // headset turned off
            var charging = await Query(fs, caps, 0x48, ct);
            return new BatteryReading(percent, charging is > 0 and < 0xFF);
        }
        return null;
    }

    private async Task<int?> Query(FileStream fs, Hid.Caps caps, byte cmd, CancellationToken ct)
    {
        try
        {
            var request = new byte[caps.OutputLength];
            new byte[] { 0x0C, 0x02, 0x03, 0x01, 0x00, cmd }.CopyTo(request, 0);
            await fs.WriteAsync(request, ct);
            var reply = await Hid.ReadUntil(fs, caps.InputLength, (r, n) => n > 6 && r[0] == 0x0C && r[5] == cmd, ReadTimeout, ct);
            return reply is null ? null : Parse(reply, cmd);
        }
        catch (IOException ex)
        {
            _log.LogDebug(ex, "Querying the HyperX headset failed");
            return null;
        }
    }

    /// <summary>The value from the dongle's response, or null (0xFF = the headset doesn't respond).</summary>
    internal static int? Parse(byte[] reply, byte cmd) =>
        reply.Length > 6 && reply[0] == 0x0C && reply[5] == cmd && reply[6] != 0xFF ? reply[6] : null;
}
