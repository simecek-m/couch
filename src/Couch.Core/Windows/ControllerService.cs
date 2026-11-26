using System.Runtime.InteropServices;
using Couch.Core.Controller;
using Couch.Core.Services;
using Microsoft.Extensions.Logging;

namespace Couch.Core.Windows;

/// <summary>
/// Sleduje připojení DualSense (HID, Sony VID 0x054C, PID 0x0CE6 / 0x0DF2 Edge) přes
/// CM_Register_Notification na rozhraní HID. Typ připojení se pozná z cesty zařízení.
/// </summary>
public sealed class ControllerService : IControllerService, IDisposable
{
    private static readonly Guid GUID_DEVINTERFACE_HID = Hid.InterfaceGuid;
    private const string BluetoothHidService = "{00001124-0000-1000-8000-00805f9b34fb}";

    private readonly ILogger _log;
    private readonly ControllerStateTracker _tracker;
    private readonly CmNotifyCallback _callback;
    private IntPtr _notification;

    public event Action<ControllerState, ControllerState>? StateChanged;

    public ControllerService(ILogger<ControllerService> log, TimeProvider? time = null)
    {
        _log = log;
        _tracker = new ControllerStateTracker(Enumerate(), time);
        _tracker.StableChanged += (prev, next) =>
        {
            _log.LogInformation("Ovladač: {Prev} → {Next}", prev.Connection, next.Connection);
            StateChanged?.Invoke(prev, next);
        };
        _log.LogInformation("Ovladač při startu: {State}", _tracker.Stable.Connection);

        _callback = OnNotify;
        var filter = new CM_NOTIFY_FILTER
        {
            cbSize = (uint)Marshal.SizeOf<CM_NOTIFY_FILTER>(),
            FilterType = CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE,
            ClassGuid = GUID_DEVINTERFACE_HID,
        };
        var rc = CM_Register_Notification(ref filter, IntPtr.Zero, _callback, out _notification);
        if (rc != CR_SUCCESS)
            _log.LogWarning("CM_Register_Notification selhal ({Code}), ovladač se nebude sledovat", rc);
    }

    public ControllerState Current => _tracker.Stable;

    private int OnNotify(IntPtr hNotify, IntPtr context, int action, IntPtr eventData, int eventDataSize)
    {
        // Příchod i odchod rozhraní: přepočítat stav z aktuálního seznamu zařízení, debounce udělá zbytek.
        if (action is CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL or CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { _tracker.Observe(Enumerate()); }
                catch (Exception ex) { _log.LogError(ex, "Výpis HID zařízení selhal"); }
            });
        }
        return 0;
    }

    /// <summary>Aktuálně přítomné DualSense. Bluetooth má přednost před kabelem.</summary>
    public static ControllerState Enumerate()
    {
        var paths = Hid.InterfacePaths();
        ControllerState? usb = null;
        foreach (var p in paths)
        {
            var (match, edge) = IsDualSense(p);
            if (!match) continue;
            var name = edge ? "DualSense Edge" : "DualSense";
            if (IsBluetooth(p)) return new ControllerState(ControllerConnection.Bluetooth, name, p);
            usb ??= new ControllerState(ControllerConnection.Usb, name, p);
        }
        return usb ?? ControllerState.Disconnected;
    }

    internal static (bool Match, bool Edge) IsDualSense(string path)
    {
        var p = path.ToUpperInvariant();
        if (!p.Contains("054C")) return (false, false);
        // USB: VID_054C&PID_0CE6; Bluetooth: ..._VID&0002054C_PID&0CE6...
        var isVid = p.Contains("VID_054C") || p.Contains("VID&0002054C") || p.Contains("VID&0001054C");
        if (!isVid) return (false, false);
        if (p.Contains("PID_0CE6") || p.Contains("PID&0CE6")) return (true, false);
        if (p.Contains("PID_0DF2") || p.Contains("PID&0DF2")) return (true, true);
        return (false, false);
    }

    internal static bool IsBluetooth(string path) =>
        path.Contains(BluetoothHidService, StringComparison.OrdinalIgnoreCase)
        || path.Contains("BTHENUM", StringComparison.OrdinalIgnoreCase)
        || path.Contains("BTHLEDEVICE", StringComparison.OrdinalIgnoreCase);

    public void Dispose()
    {
        if (_notification != IntPtr.Zero)
        {
            CM_Unregister_Notification(_notification);
            _notification = IntPtr.Zero;
        }
        _tracker.Dispose();
    }

    // --- cfgmgr32 ---

    private const int CR_SUCCESS = 0;
    private const int CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE = 0;
    private const int CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL = 0;
    private const int CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL = 1;

    private delegate int CmNotifyCallback(IntPtr hNotify, IntPtr context, int action, IntPtr eventData, int eventDataSize);

    /// <summary>CM_NOTIFY_FILTER: 16 bajtů hlavičky + union (největší člen je WCHAR[200]).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 416)]
    private struct CM_NOTIFY_FILTER
    {
        [FieldOffset(0)] public uint cbSize;
        [FieldOffset(4)] public uint Flags;
        [FieldOffset(8)] public int FilterType;
        [FieldOffset(12)] public uint Reserved;
        [FieldOffset(16)] public Guid ClassGuid;
    }

    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Register_Notification(ref CM_NOTIFY_FILTER pFilter, IntPtr pContext, CmNotifyCallback pCallback, out IntPtr pNotifyContext);

    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Unregister_Notification(IntPtr notifyContext);
}
