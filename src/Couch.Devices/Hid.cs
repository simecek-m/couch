using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Couch.Devices;

/// <summary>HID access for plugins: listing interfaces, opening a device, input, output and feature reports.</summary>
public static class Hid
{
    public static readonly Guid InterfaceGuid = new("4D1E55B2-F16F-11CF-88CB-001111000030");

    public readonly record struct Caps(ushort UsagePage, ushort Usage, int InputLength, int OutputLength, int FeatureLength);

    /// <summary>Paths of all present HID interfaces.</summary>
    public static List<string> InterfacePaths()
    {
        var guid = InterfaceGuid;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (CM_Get_Device_Interface_List_Size(out var len, ref guid, null, 0) != 0) return [];
            var buffer = new char[len];
            var rc = CM_Get_Device_Interface_List(ref guid, null, buffer, len, 0);
            if (rc == 0x1A) continue; // CR_BUFFER_SMALL: a device was added in the meantime
            if (rc != 0) return [];
            return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();
        }
        return [];
    }

    /// <summary>
    /// Opens a HID device for reading and writing with shared access (neither Steam nor the vendor's software lose reports;
    /// every open handle gets its own copy of the input reports).
    /// </summary>
    public static FileStream? Open(string path, out Caps caps)
    {
        caps = default;
        var h = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
        if (h.IsInvalid)
        {
            h.Dispose();
            return null;
        }
        if (!HidD_GetPreparsedData(h, out var pp))
        {
            h.Dispose();
            return null;
        }
        try
        {
            if (HidP_GetCaps(pp, out var c) != HIDP_STATUS_SUCCESS)
            {
                h.Dispose();
                return null;
            }
            caps = new Caps(c.UsagePage, c.Usage, c.InputReportByteLength, c.OutputReportByteLength, c.FeatureReportByteLength);
        }
        finally
        {
            HidD_FreePreparsedData(pp);
        }
        return new FileStream(h, FileAccess.ReadWrite, 0, isAsync: true);
    }

    /// <summary>Reads input reports until <paramref name="accept"/> returns true, at most until the timeout.</summary>
    public static async Task<byte[]?> ReadUntil(FileStream fs, int length, Func<byte[], int, bool> accept, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            while (true)
            {
                var buffer = new byte[Math.Max(length, 1)];
                var n = await fs.ReadAsync(buffer, cts.Token).ConfigureAwait(false);
                if (n > 0 && accept(buffer, n)) return buffer;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    public static bool GetFeature(FileStream fs, byte[] buffer) =>
        HidD_GetFeature(fs.SafeFileHandle, buffer, buffer.Length);

    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 1;
    private const uint FILE_SHARE_WRITE = 2;
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_FLAG_OVERLAPPED = 0x40000000;
    private const int HIDP_STATUS_SUCCESS = 0x00110000;

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDP_CAPS
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_List_Size(out int pulLen, ref Guid interfaceClassGuid, string? pDeviceID, uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_List(ref Guid interfaceClassGuid, string? pDeviceID, [Out] char[] buffer, int bufferLen, uint ulFlags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("hid.dll")]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr preparsed);

    [DllImport("hid.dll")]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsed);

    [DllImport("hid.dll")]
    private static extern int HidP_GetCaps(IntPtr preparsed, out HIDP_CAPS caps);

    [DllImport("hid.dll")]
    private static extern bool HidD_GetFeature(SafeFileHandle device, byte[] buffer, int length);
}
