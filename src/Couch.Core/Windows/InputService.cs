using System.Runtime.InteropServices;
using Couch.Core.Services;
using Microsoft.Extensions.Logging;

namespace Couch.Core.Windows;

/// <summary>
/// Remote mouse and keyboard via SendInput. Text goes through KEYEVENTF_UNICODE, so Czech
/// diacritics come out right regardless of the keyboard layout.
/// </summary>
public sealed class InputService(ILogger<InputService> log) : IInputService
{
    private readonly object _gate = new();
    private double _remX, _remY, _remWheel;

    public void Move(double dx, double dy)
    {
        if (!double.IsFinite(dx) || !double.IsFinite(dy)) return;
        dx = Math.Clamp(dx, -2000, 2000);
        dy = Math.Clamp(dy, -2000, 2000);
        int ix, iy;
        lock (_gate)
        {
            var (gx, gy) = Accelerate(dx, dy);
            _remX += gx;
            _remY += gy;
            ix = (int)Math.Truncate(_remX);
            iy = (int)Math.Truncate(_remY);
            _remX -= ix;
            _remY -= iy;
        }
        if (ix == 0 && iy == 0) return;
        Send(MouseInput(ix, iy, 0, MOUSEEVENTF_MOVE));
    }

    /// <summary>Pointer acceleration: a slow swipe = precision, a fast one = across the whole screen.</summary>
    internal static (double, double) Accelerate(double dx, double dy)
    {
        var speed = Math.Sqrt(dx * dx + dy * dy);
        var gain = Math.Clamp(1.0 + (speed - 2.0) * 0.09, 1.0, 3.5);
        return (dx * gain * 1.4, dy * gain * 1.4);
    }

    public void Button(MouseButton button, bool down)
    {
        var flag = (button, down) switch
        {
            (MouseButton.Left, true) => MOUSEEVENTF_LEFTDOWN,
            (MouseButton.Left, false) => MOUSEEVENTF_LEFTUP,
            (MouseButton.Right, true) => MOUSEEVENTF_RIGHTDOWN,
            _ => MOUSEEVENTF_RIGHTUP,
        };
        Send(MouseInput(0, 0, 0, flag));
    }

    public void Scroll(double dy)
    {
        if (!double.IsFinite(dy)) return;
        int wheel;
        lock (_gate)
        {
            // Natural direction as on a touchpad: fingers up = content down. About 40 px of swipe = one wheel notch (120).
            _remWheel += Math.Clamp(dy, -1000, 1000) * 3.0;
            wheel = (int)Math.Truncate(_remWheel);
            _remWheel -= wheel;
        }
        if (wheel == 0) return;
        Send(MouseInput(0, 0, wheel, MOUSEEVENTF_WHEEL));
    }

    public void Text(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (text.Length > 2000) text = text[..2000];
        var inputs = new List<INPUT>(text.Length * 2);
        foreach (var ch in text.ReplaceLineEndings("\n"))
        {
            if (ch == '\n')
            {
                inputs.Add(KeyInput(VK_RETURN, false));
                inputs.Add(KeyInput(VK_RETURN, true));
                continue;
            }
            if (char.IsControl(ch) && ch != '\t') continue;
            inputs.Add(UnicodeInput(ch, false));
            inputs.Add(UnicodeInput(ch, true));
        }
        Send([.. inputs]);
    }

    public bool Key(string combo)
    {
        var parts = combo.ToLowerInvariant().Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length is 0 or > 4) return false;
        var keys = new List<ushort>();
        foreach (var p in parts)
        {
            if (!Keys.TryGetValue(p, out var vk))
            {
                log.LogWarning("Unknown key {Key} in {Combo}", p, combo);
                return false;
            }
            keys.Add(vk);
        }
        var inputs = new List<INPUT>();
        foreach (var k in keys) inputs.Add(KeyInput(k, false));
        for (var i = keys.Count - 1; i >= 0; i--) inputs.Add(KeyInput(keys[i], true));
        Send([.. inputs]);
        return true;
    }

    private void Send(params INPUT[] inputs)
    {
        if (inputs.Length == 0) return;
        var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        // SendInput silently fails over a window with higher privileges (UIPI) or on the lock screen.
        if (sent != inputs.Length)
            log.LogDebug("SendInput sent {Sent} of {Total} (error {Error})", sent, inputs.Length, Marshal.GetLastWin32Error());
    }

    private static INPUT MouseInput(int dx, int dy, int data, uint flags) => new()
    {
        type = INPUT_MOUSE,
        u = new InputUnion { mi = new MOUSEINPUT { dx = dx, dy = dy, mouseData = data, dwFlags = flags } },
    };

    private static INPUT KeyInput(ushort vk, bool up)
    {
        uint flags = up ? KEYEVENTF_KEYUP : 0;
        if (ExtendedKeys.Contains(vk)) flags |= KEYEVENTF_EXTENDEDKEY;
        return new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = flags } } };
    }

    private static INPUT UnicodeInput(char ch, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = KEYEVENTF_UNICODE | (up ? KEYEVENTF_KEYUP : 0) } },
    };

    private const ushort VK_RETURN = 0x0D;

    internal static readonly Dictionary<string, ushort> Keys = BuildKeys();

    private static Dictionary<string, ushort> BuildKeys()
    {
        var k = new Dictionary<string, ushort>
        {
            ["esc"] = 0x1B, ["escape"] = 0x1B, ["enter"] = 0x0D, ["tab"] = 0x09, ["space"] = 0x20, ["mezerník"] = 0x20,
            ["backspace"] = 0x08, ["delete"] = 0x2E, ["del"] = 0x2E, ["insert"] = 0x2D,
            ["shift"] = 0x10, ["ctrl"] = 0x11, ["control"] = 0x11, ["alt"] = 0x12, ["win"] = 0x5B,
            ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28,
            ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pagedown"] = 0x22,
            ["volumemute"] = 0xAD, ["volumedown"] = 0xAE, ["volumeup"] = 0xAF,
            ["medianext"] = 0xB0, ["mediaprev"] = 0xB1, ["mediastop"] = 0xB2, ["mediaplaypause"] = 0xB3,
        };
        for (var i = 0; i < 26; i++) k[((char)('a' + i)).ToString()] = (ushort)(0x41 + i);
        for (var i = 0; i < 10; i++) k[i.ToString()] = (ushort)(0x30 + i);
        for (var i = 1; i <= 12; i++) k["f" + i] = (ushort)(0x70 + i - 1);
        return k;
    }

    private static readonly HashSet<ushort> ExtendedKeys = [0x5B, 0x25, 0x26, 0x27, 0x28, 0x24, 0x23, 0x21, 0x22, 0x2D, 0x2E];

    // --- user32 ---

    private const uint INPUT_MOUSE = 0;
    private const uint INPUT_KEYBOARD = 1;
    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    private const uint MOUSEEVENTF_WHEEL = 0x0800;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_UNICODE = 0x0004;

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public int mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
}
