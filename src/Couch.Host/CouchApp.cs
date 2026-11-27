using Couch.Core.Modes;
using Couch.Core.Services;
using Couch.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Couch.Host;

/// <summary>Ikona v oznamovací oblasti s menu Televize, Počítač, Otevřít, Ukončit. Aplikace žije, dokud uživatel nedá Ukončit.</summary>
internal sealed class CouchApp : ApplicationContext
{
    private readonly ILogger _log;
    private readonly CouchRuntime _rt;
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _couchItem;
    private readonly ToolStripMenuItem _deskItem;
    private readonly Control _ui;
    private readonly EventWaitHandle _showEvent;
    private readonly RegisteredWaitHandle _showWait;
    private MainWindow? _window;
    private bool _exiting;

    public CouchApp(ILoggerFactory loggerFactory, bool startHidden)
    {
        _log = loggerFactory.CreateLogger<CouchApp>();

        // Neviditelný ovládací prvek pro přepnutí na UI vlákno z událostí služeb.
        _ui = new Control();
        _ui.CreateControl();

        _rt = new CouchRuntime(loggerFactory);
        // Start mimo UI vlákno: čekání uvnitř (Kestrel, firewall přes UAC) by se jinak vracelo na blokované UI vlákno (deadlock).
        Task.Run(_rt.StartAsync).GetAwaiter().GetResult();

        _couchItem = new ToolStripMenuItem("Televize", null, (_, _) => Activate(ModeId.Couch));
        _deskItem = new ToolStripMenuItem("Počítač", null, (_, _) => Activate(ModeId.Desk));
        var menu = new ContextMenuStrip();
        menu.Items.Add(_couchItem);
        menu.Items.Add(_deskItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Otevřít", null, (_, _) => ShowWindow()) { Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add(new ToolStripMenuItem("Ukončit", null, (_, _) => Exit()));

        _tray = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "Couch",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };

        _rt.Modes.Changed += () => _ui.BeginInvoke(UpdateTray);
        UpdateTray();

        // Druhá instance dá vědět přes pojmenovanou událost.
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) => _ui.BeginInvoke(ShowWindow), null, Timeout.Infinite, executeOnlyOnce: false);

        if (!startHidden) ShowWindow();
    }

    internal static Icon LoadIcon()
    {
        using var s = typeof(CouchApp).Assembly.GetManifestResourceStream("Couch.Host.Assets.couch.ico");
        return s is null ? SystemIcons.Application : new Icon(s);
    }

    private void UpdateTray()
    {
        var active = _rt.Modes.ActiveMode;
        _couchItem.Checked = active == ModeId.Couch;
        _deskItem.Checked = active == ModeId.Desk;
        var busy = _rt.Modes.IsActivating;
        _couchItem.Enabled = _deskItem.Enabled = !busy;
        var name = active switch { ModeId.Couch => "Televize", ModeId.Desk => "Počítač", _ => "žádný preset" };
        _tray.Text = busy ? "Couch – přepínám…" : $"Couch – {name}";
    }

    private void Activate(ModeId id)
    {
        _ = Task.Run(async () =>
        {
            var result = await _rt.Modes.ActivateAsync(id, "tray");
            if (!result.Ok) _ui.BeginInvoke(() => ShowFailure(result));
        });
    }

    private void ShowFailure(ActivationResult result)
    {
        var lines = result.Steps.Where(s => s.Status == StepStatus.Failed)
            .Select(s => $"{StepName(s.Step)}: {s.Message}");
        _tray.ShowBalloonTip(8000, $"Preset {(result.Mode == ModeId.Couch ? "Televize" : "Počítač")} se nepřepnul celý",
            string.Join("\n", lines), ToolTipIcon.Warning);
    }

    private static string StepName(string step) => step switch
    {
        ModeService.StepDisplay => "Obraz",
        ModeService.StepAudio => "Zvuk",
        _ => "Steam",
    };

    private void ShowWindow()
    {
        if (_exiting) return;
        if (_window is null || _window.IsDisposed)
        {
            _window = new MainWindow(_rt);
            _window.FormClosing += (_, e) =>
            {
                // Zavření okna Couch neukončí, jen ho schová do lišty.
                if (!_exiting && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    _window.Hide();
                }
            };
        }
        _window.ShowAndActivate();
    }

    private void Exit()
    {
        if (_exiting) return;
        _exiting = true;
        _log.LogInformation("Ukončuji");
        _tray.Visible = false;
        _window?.Close();
        try { Task.Run(_rt.StopAsync).Wait(TimeSpan.FromSeconds(5)); }
        catch (Exception ex) { _log.LogWarning(ex, "Zastavení serverů selhalo"); }
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _showWait.Unregister(null);
            _showEvent.Dispose();
            _tray.Dispose();
            _window?.Dispose();
            _rt.Dispose();
            _ui.Dispose();
        }
        base.Dispose(disposing);
    }
}
