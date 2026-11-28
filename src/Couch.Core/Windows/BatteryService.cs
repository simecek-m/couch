using Couch.Core.Services;
using Microsoft.Extensions.Logging;

namespace Couch.Core.Windows;

/// <summary>
/// Batteries of the DualSense and the HyperX Cloud III S Wireless headset (USB dongle).
/// Neither device reports battery changes by itself and Windows has no notification for them, so they are read once a minute
/// and right after the controller connects or disconnects.
/// </summary>
public sealed class BatteryService : IBatteryService, IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(1.5);

    private readonly IControllerService _controller;
    private readonly ILogger _log;
    private readonly Timer _timer;
    private int _running;
    private IReadOnlyList<DeviceBattery> _current = [];

    public event Action? Changed;

    public BatteryService(IControllerService controller, ILogger<BatteryService> log)
    {
        _controller = controller;
        _log = log;
        _controller.StateChanged += OnControllerChanged;
        _timer = new Timer(_ => Kick(), null, TimeSpan.FromSeconds(1), Interval);
    }

    public IReadOnlyList<DeviceBattery> Current => _current;

    private void OnControllerChanged(ControllerState prev, ControllerState next) => Kick();

    private void Kick()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try { await RefreshAsync(); }
            catch (Exception ex) { _log.LogWarning(ex, "Reading batteries failed"); }
            finally { Interlocked.Exchange(ref _running, 0); }
        });
    }

    private async Task RefreshAsync()
    {
        var list = new List<DeviceBattery>();
        var paths = Hid.InterfacePaths();

        var headset = await ReadHyperX(paths);
        if (headset is not null) list.Add(headset);

        var c = _controller.Current;
        if (c.Connection != ControllerConnection.None && c.Path is not null)
        {
            var reading = await ReadDualSense(c.Path, c.Connection == ControllerConnection.Bluetooth);
            list.Add(new DeviceBattery(BatteryDeviceKind.Controller, c.Name ?? "DualSense", reading?.Percent, reading?.Charging ?? false));
        }

        if (list.SequenceEqual(_current)) return;
        _current = list;
        _log.LogInformation("Batteries: {Batteries}", string.Join(", ", list.Select(b => $"{b.Name} {b.Percent?.ToString() ?? "?"} %{(b.Charging ? " charging" : "")}")));
        Changed?.Invoke();
    }

    // --- HyperX Cloud III S Wireless ---

    /// <summary>
    /// Dongle 03F0:02CC (or 06BE), interface 3, the collection with usage page 0x01C0. The query is the output report
    /// <c>0C 02 03 01 00 &lt;cmd&gt;</c> padded with zeros; the response is input report 0x0C with the command in byte 5
    /// and the value in byte 6. Command 0x06 = battery in %, 0x48 = charging (0 = not charging).
    /// Verified on this PC: response 0C 02 03 01 00 06 1C 0E B1 = 28 % (3761 mV).
    /// </summary>
    private async Task<DeviceBattery?> ReadHyperX(List<string> paths)
    {
        foreach (var path in paths.Where(IsHyperXDongle))
        {
            using var fs = Hid.Open(path, out var caps);
            if (fs is null || caps.UsagePage != 0x01C0 || caps.OutputLength < 6) continue;

            var percent = await QueryHyperX(fs, caps, 0x06);
            if (percent is null || percent > 100)
                return new DeviceBattery(BatteryDeviceKind.Headset, HyperXName, null, false); // headset turned off
            var charging = await QueryHyperX(fs, caps, 0x48);
            return new DeviceBattery(BatteryDeviceKind.Headset, HyperXName, percent, charging is > 0 and < 0xFF);
        }
        return null;
    }

    public const string HyperXName = "HyperX Cloud III S";

    internal static bool IsHyperXDongle(string path) =>
        path.Contains("VID_03F0", StringComparison.OrdinalIgnoreCase)
        && (path.Contains("PID_02CC", StringComparison.OrdinalIgnoreCase) || path.Contains("PID_06BE", StringComparison.OrdinalIgnoreCase))
        && path.Contains("MI_03", StringComparison.OrdinalIgnoreCase);

    private async Task<int?> QueryHyperX(FileStream fs, Hid.Caps caps, byte cmd)
    {
        try
        {
            var request = new byte[caps.OutputLength];
            new byte[] { 0x0C, 0x02, 0x03, 0x01, 0x00, cmd }.CopyTo(request, 0);
            await fs.WriteAsync(request);
            var reply = await Hid.ReadUntil(fs, caps.InputLength, (r, n) => n > 6 && r[0] == 0x0C && r[5] == cmd, ReadTimeout, CancellationToken.None);
            return reply is null ? null : ParseHyperX(reply, cmd);
        }
        catch (IOException ex)
        {
            _log.LogDebug(ex, "Querying the HyperX headset failed");
            return null;
        }
    }

    /// <summary>The value from the dongle's response, or null (0xFF = the headset doesn't respond).</summary>
    internal static int? ParseHyperX(byte[] reply, byte cmd) =>
        reply.Length > 6 && reply[0] == 0x0C && reply[5] == cmd && reply[6] != 0xFF ? reply[6] : null;

    // --- DualSense ---

    /// <summary>
    /// The battery state is in the input report (according to the Linux hid-playstation driver): USB report 0x01 byte 53,
    /// Bluetooth report 0x31 byte 54. Over Bluetooth the controller sends full 0x31 reports only after
    /// feature report 0x05 (calibration) is read; Steam and Windows game drivers do the same.
    /// </summary>
    private async Task<(int Percent, bool Charging)?> ReadDualSense(string path, bool bluetooth)
    {
        try
        {
            using var fs = Hid.Open(path, out var caps);
            if (fs is null) return null;
            if (bluetooth && caps.FeatureLength > 0)
            {
                var feature = new byte[caps.FeatureLength];
                feature[0] = 0x05;
                Hid.GetFeature(fs, feature);
            }
            var report = await Hid.ReadUntil(fs, caps.InputLength, (r, n) => ParseDualSense(r, n) is not null, ReadTimeout, CancellationToken.None);
            return report is null ? null : ParseDualSense(report, report.Length);
        }
        catch (IOException ex)
        {
            _log.LogDebug(ex, "Reading the DualSense battery failed");
            return null;
        }
    }

    internal static (int Percent, bool Charging)? ParseDualSense(byte[] r, int n)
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
            0x0 => (Math.Min(level * 10 + 5, 100), false), // discharging
            0x1 => (Math.Min(level * 10 + 5, 100), true),  // charging
            0x2 => (100, false),                           // full
            _ => null,                                     // charging error / temperature out of range
        };
    }

    public void Dispose()
    {
        _controller.StateChanged -= OnControllerChanged;
        _timer.Dispose();
    }
}
