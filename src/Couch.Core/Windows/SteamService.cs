using System.ComponentModel;
using System.Diagnostics;
using Couch.Core.Localization;
using Couch.Core.Services;
using Couch.Core.Settings;
using Microsoft.Extensions.Logging;
using static Couch.Core.Windows.User32;

namespace Couch.Core.Windows;

/// <summary>
/// Stav Steamu (proces steam.exe, okno Big Picture) a přepínání přes steam:// URL.
/// Okna se sledují přes SetWinEventHook ve vlastním vlákně se smyčkou zpráv, bez dotazování.
/// </summary>
public sealed class SteamService : ISteamService, IDisposable
{
    /// <summary>
    /// Okno Big Picture (Steam 2025, ověřeno): proces steamwebhelper.exe, třída SDL_app, titulek podle jazyka Steamu,
    /// např. „Steam Big Picture Mode“ nebo „Steam – režim Big Picture“. Proto se hledá „Steam“ + „Big Picture“.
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
                // Neběžící Steam nespouštět jen kvůli ukončení; steam://exit ho ukončí jako volba Konec v jeho menu.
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

            // Okno: zavřít Big Picture, pokud běží, a otevřít hlavní okno (Steam spustí, když neběží).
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
            _log.LogWarning(ex, "steam:// URL nejde otevřít");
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
        // Okna nového UI Steamu (hlavní okno i Big Picture) vlastní steamwebhelper, ne steam.exe.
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
        // Vytvoření, zničení, zobrazení a skrytí okna; změna titulku zachytí přepnutí Steamu do Big Picture.
        var hook1 = SetWinEventHook(EVENT_OBJECT_CREATE, EVENT_OBJECT_HIDE, IntPtr.Zero, _hookProc, 0, 0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        var hook2 = SetWinEventHook(EVENT_OBJECT_NAMECHANGE, EVENT_OBJECT_NAMECHANGE, IntPtr.Zero, _hookProc, 0, 0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        if (hook1 == IntPtr.Zero || hook2 == IntPtr.Zero)
            _log.LogWarning("SetWinEventHook selhal, stav Steamu se nebude aktualizovat sám");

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
        // Jen okna jako celek; přepočet se sloučí do jednoho po utišení událostí.
        if (idObject != OBJID_WINDOW || idChild != 0) return;
        _debounce.Change(300, Timeout.Infinite);
    }

    private void Recheck()
    {
        var now = Detect();
        if (now == _state) return;
        _state = now;
        _log.LogInformation("Steam: běží {Running}, Big Picture {BigPicture}", now.Running, now.BigPicture);
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _debounce.Dispose();
    }
}
