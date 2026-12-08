using System.Runtime.InteropServices;
using Couch.Core.Services;
using Couch.Devices;
using Microsoft.Extensions.Logging;

namespace Couch.Core.Windows;

/// <summary>Present HID interfaces; reports arrivals and removals via CM_Register_Notification on the HID interface class.</summary>
public sealed class HidWatcher : IHidSource, IDisposable
{
    private readonly ILogger _log;
    private readonly CmNotifyCallback _callback;
    private IntPtr _notification;

    public event Action? Changed;

    public HidWatcher(ILogger<HidWatcher> log)
    {
        _log = log;
        _callback = OnNotify;
        var filter = new CM_NOTIFY_FILTER
        {
            cbSize = (uint)Marshal.SizeOf<CM_NOTIFY_FILTER>(),
            FilterType = CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE,
            ClassGuid = Hid.InterfaceGuid,
        };
        var rc = CM_Register_Notification(ref filter, IntPtr.Zero, _callback, out _notification);
        if (rc != CR_SUCCESS)
            _log.LogWarning("CM_Register_Notification failed ({Code}), devices won't be tracked", rc);
    }

    public IReadOnlyList<HidInterface> Enumerate() => Hid.InterfacePaths().Select(HidInterface.Parse).ToList();

    private int OnNotify(IntPtr hNotify, IntPtr context, int action, IntPtr eventData, int eventDataSize)
    {
        // Off the notification thread: listeners enumerate devices, and debounce does the rest.
        if (action is CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL or CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL)
            ThreadPool.QueueUserWorkItem(_ => Changed?.Invoke());
        return 0;
    }

    public void Dispose()
    {
        if (_notification != IntPtr.Zero)
        {
            CM_Unregister_Notification(_notification);
            _notification = IntPtr.Zero;
        }
    }

    // --- cfgmgr32 ---

    private const int CR_SUCCESS = 0;
    private const int CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE = 0;
    private const int CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL = 0;
    private const int CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL = 1;

    private delegate int CmNotifyCallback(IntPtr hNotify, IntPtr context, int action, IntPtr eventData, int eventDataSize);

    /// <summary>CM_NOTIFY_FILTER: 16-byte header + union (the largest member is WCHAR[200]).</summary>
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
