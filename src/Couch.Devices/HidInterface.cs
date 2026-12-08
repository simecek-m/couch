using System.Globalization;
using System.Text.RegularExpressions;

namespace Couch.Devices;

/// <summary>
/// One HID interface (top-level collection) with the IDs parsed from its path. A device usually has several.
/// USB: <c>\?\HID#VID_054C&amp;PID_0CE6&amp;MI_03&amp;Col01#…</c>; Bluetooth: <c>\?\HID#{00001124-…}_VID&amp;0002054C_PID&amp;0CE6#…</c>.
/// </summary>
public sealed partial record HidInterface(string Path, ushort VendorId, ushort ProductId, int? Interface, bool Bluetooth)
{
    private const string BluetoothHidService = "{00001124-0000-1000-8000-00805f9b34fb}";

    public bool Is(ushort vendorId, params ushort[] productIds) =>
        VendorId == vendorId && (productIds.Length == 0 || productIds.Contains(ProductId));

    /// <summary>The path without the collection and interface-class suffix: the same for all collections of one interface.</summary>
    public string Instance => Path.Split('#') is { Length: >= 3 } parts ? parts[2] : Path;

    public static HidInterface Parse(string path)
    {
        var vid = Vid().Match(path);
        var pid = Pid().Match(path);
        var mi = Mi().Match(path);
        // Bluetooth VIDs carry a 4-digit source prefix (0001 Bluetooth SIG, 0002 USB-IF): keep the last four digits.
        return new HidInterface(
            path,
            vid.Success ? ushort.Parse(vid.Groups[1].Value[^4..], NumberStyles.HexNumber) : (ushort)0,
            pid.Success ? ushort.Parse(pid.Groups[1].Value, NumberStyles.HexNumber) : (ushort)0,
            mi.Success ? int.Parse(mi.Groups[1].Value, NumberStyles.HexNumber) : null,
            IsBluetooth(path));
    }

    public static bool IsBluetooth(string path) =>
        path.Contains(BluetoothHidService, StringComparison.OrdinalIgnoreCase)
        || path.Contains("BTHENUM", StringComparison.OrdinalIgnoreCase)
        || path.Contains("BTHLEDEVICE", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"VID[_&]([0-9A-F]{4,8})", RegexOptions.IgnoreCase)]
    private static partial Regex Vid();

    [GeneratedRegex(@"PID[_&]([0-9A-F]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex Pid();

    [GeneratedRegex(@"MI_([0-9A-F]{2})", RegexOptions.IgnoreCase)]
    private static partial Regex Mi();
}
