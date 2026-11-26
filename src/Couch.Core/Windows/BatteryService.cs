using Couch.Core.Services;
using Microsoft.Extensions.Logging;

namespace Couch.Core.Windows;

/// <summary>
/// Baterie DualSense a sluchátek HyperX Cloud III S Wireless (USB dongle).
/// Ani jedno zařízení změny baterie samo nehlásí a Windows pro ně notifikaci nemá, proto se čtou jednou za minutu
/// a hned po připojení nebo odpojení ovladače.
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
            catch (Exception ex) { _log.LogWarning(ex, "Čtení baterií selhalo"); }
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
        _log.LogInformation("Baterie: {Batteries}", string.Join(", ", list.Select(b => $"{b.Name} {b.Percent?.ToString() ?? "?"} %{(b.Charging ? " nabíjí" : "")}")));
        Changed?.Invoke();
    }

    // --- HyperX Cloud III S Wireless ---

    /// <summary>
    /// Dongle 03F0:02CC (nebo 06BE), rozhraní 3, kolekce s usage page 0x01C0. Dotaz je výstupní report
    /// <c>0C 02 03 01 00 &lt;cmd&gt;</c> doplněný nulami; odpověď je vstupní report 0x0C s příkazem v bajtu 5
    /// a hodnotou v bajtu 6. Příkaz 0x06 = baterie v %, 0x48 = nabíjení (0 = nenabíjí).
    /// Ověřeno na tomto PC: odpověď 0C 02 03 01 00 06 1C 0E B1 = 28 % (3761 mV).
    /// </summary>
    private async Task<DeviceBattery?> ReadHyperX(List<string> paths)
    {
        foreach (var path in paths.Where(IsHyperXDongle))
        {
            using var fs = Hid.Open(path, out var caps);
            if (fs is null || caps.UsagePage != 0x01C0 || caps.OutputLength < 6) continue;

            var percent = await QueryHyperX(fs, caps, 0x06);
            if (percent is null || percent > 100)
                return new DeviceBattery(BatteryDeviceKind.Headset, HyperXName, null, false); // sluchátka vypnutá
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
            _log.LogDebug(ex, "Dotaz na sluchátka HyperX selhal");
            return null;
        }
    }

    /// <summary>Hodnota z odpovědi donglu, nebo null (0xFF = sluchátka neodpovídají).</summary>
    internal static int? ParseHyperX(byte[] reply, byte cmd) =>
        reply.Length > 6 && reply[0] == 0x0C && reply[5] == cmd && reply[6] != 0xFF ? reply[6] : null;

    // --- DualSense ---

    /// <summary>
    /// Stav baterie je ve vstupním reportu (podle linuxového ovladače hid-playstation): USB report 0x01 bajt 53,
    /// Bluetooth report 0x31 bajt 54. Přes Bluetooth posílá ovladač plné reporty 0x31 až po přečtení
    /// feature reportu 0x05 (kalibrace), stejně to dělá Steam i Windows ovladače her.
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
            _log.LogDebug(ex, "Čtení baterie DualSense selhalo");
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
            0x0 => (Math.Min(level * 10 + 5, 100), false), // vybíjí se
            0x1 => (Math.Min(level * 10 + 5, 100), true),  // nabíjí se
            0x2 => (100, false),                           // nabito
            _ => null,                                     // chyba nabíjení / teplota mimo rozsah
        };
    }

    public void Dispose()
    {
        _controller.StateChanged -= OnControllerChanged;
        _timer.Dispose();
    }
}
