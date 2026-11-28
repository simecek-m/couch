using System.ComponentModel;
using System.Diagnostics;
using Couch.Core.Localization;
using Couch.Core.Services;
using Couch.Core.Settings;
using Microsoft.Extensions.Logging;
using static Couch.Core.Windows.User32;

namespace Couch.Core.Windows;

/// <summary>
/// Steam state (the steam.exe process, the Big Picture window) and switching via steam:// URLs.
/// Windows are tracked with SetWinEventHook on a dedicated thread with a message loop, no polling.
/// </summary>
public sealed class SteamService : ISteamService, IDisposable
{
    /// <summary>
    /// The Big Picture window (Steam 2025, verified): process steamwebhelper.exe, class SDL_app, title depends on Steam's language,
    /// e.g. "Steam Big Picture Mode" or "Steam – režim Big Picture". That's why it looks for "Steam" + "Big Picture".
    /// </summary>
    internal static bool IsBigPictureTitle(string title) =>
        title.StartsWith("Steam", StringComparison.OrdinalIgnoreCase)
        && title.Contains("Big Picture", StringComparison.OrdinalIgnoreCase);

    private readonly ILogger _log;
    private readonly Thread _thread;
    private readonly Timer _debounce;
    private WinEventDelegate? _hookProc;
    private uint _threadId;
    private SteamState _state;

    public event Action? Changed;

    public SteamService(ILogger<SteamService> log)
    {
        _log = log;
        _state = Detect();
        _debounce = new Timer(_ => Recheck(), null, Timeout.Infinite, Timeout.Infinite);
        _thread = new Thread(HookLoop) { IsBackground = true, Name = "Couch.SteamWatch" };
        _thread.Start();
    }

    public SteamState GetState() => _state;

    public async Task<StepOutcome> ApplyAsync(SteamAction action, CancellationToken ct = default)
    {
        if (action == SteamAction.Keep) return StepOutcome.Skip();

        var s = Detect();
        try
        {
            if (action == SteamAction.Close)
            {
                // Don't start Steam just to quit it; steam://exit quits it like the Exit item in its menu.
                if (!s.Running) return StepOutcome.Already();
                Open("steam://exit");
                return StepOutcome.Done(Texts.SteamClosing);
            }

            if (action == SteamAction.BigPicture)
            {
                if (s.BigPicture) return StepOutcome.Already();
                Open("steam://open/bigpicture");
                return StepOutcome.Done(s.Running ? null : Texts.SteamStarting);
            }

            // Window: close Big Picture if it's running and open the main window (starts Steam if it isn't running).
            if (s.BigPicture)
            {
                Open("steam://close/bigpicture");
                for (var i = 0; i < 20 && Detect().BigPicture; i++) await Task.Delay(150, ct);
            }
            Open("steam://open/main");
            return StepOutcome.Done(s.Running ? null : Texts.SteamStarting);
        }
        catch (Win32Exception ex)
        {
            _log.LogWarning(ex, "Can't open the steam:// URL");
            return StepOutcome.Fail(Texts.SteamMissing);
        }
    }

    private static void Open(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();

    public static SteamState Detect()
    {
        var steam = Process.GetProcessesByName("steam");
        var running = steam.Length > 0;
        var helpers = Process.GetProcessesByName("steamwebhelper");
        // Windows of the new Steam UI (both the main window and Big Picture) belong to steamwebhelper, not steam.exe.
        var pids = steam.Concat(helpers).Select(p => (uint)p.Id).ToHashSet();
        foreach (var p in steam.Concat(helpers)) p.Dispose();
        if (!running) return new SteamState(false, false);

        var bigPicture = false;
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out var pid);
            if (!pids.Contains(pid)) return true;
            if (IsBigPictureTitle(WindowText(hwnd)))
            {
                bigPicture = true;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return new SteamState(true, bigPicture);
    }

    private void HookLoop()
    {
        _threadId = GetCurrentThreadId();
        _hookProc = OnWinEvent;
        // Window creation, destruction, show and hide; a title change catches Steam switching to Big Picture.
        var hook1 = SetWinEventHook(EVENT_OBJECT_CREATE, EVENT_OBJECT_HIDE, IntPtr.Zero, _hookProc, 0, 0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        var hook2 = SetWinEventHook(EVENT_OBJECT_NAMECHANGE, EVENT_OBJECT_NAMECHANGE, IntPtr.Zero, _hookProc, 0, 0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        if (hook1 == IntPtr.Zero || hook2 == IntPtr.Zero)
            _log.LogWarning("SetWinEventHook failed, the Steam state won't update by itself");

        while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }

        if (hook1 != IntPtr.Zero) UnhookWinEvent(hook1);
        if (hook2 != IntPtr.Zero) UnhookWinEvent(hook2);
    }

    private void OnWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        // Only whole windows; recomputations are merged into one once the events settle.
        if (idObject != OBJID_WINDOW || idChild != 0) return;
        _debounce.Change(300, Timeout.Infinite);
    }

    private void Recheck()
    {
        var now = Detect();
        if (now == _state) return;
        _state = now;
        _log.LogInformation("Steam: running {Running}, Big Picture {BigPicture}", now.Running, now.BigPicture);
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _debounce.Dispose();
    }
}
