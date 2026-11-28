using Couch.Core.Localization;
using Couch.Core.Modes;
using Couch.Core.Services;
using Couch.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Couch.Host;

/// <summary>Notification area icon with the menu Television, Computer, Open, Exit. The app lives until the user picks Exit.</summary>
internal sealed class CouchApp : ApplicationContext
{
    private readonly ILogger _log;
    private readonly CouchRuntime _rt;
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _couchItem;
    private readonly ToolStripMenuItem _deskItem;
    private readonly ToolStripMenuItem _openItem;
    private readonly ToolStripMenuItem _exitItem;
    private readonly Control _ui;
    private readonly EventWaitHandle _showEvent;
    private readonly RegisteredWaitHandle _showWait;
    private MainWindow? _window;
    private bool _exiting;

    public CouchApp(ILoggerFactory loggerFactory, bool startHidden)
    {
        _log = loggerFactory.CreateLogger<CouchApp>();

        // Invisible control for switching to the UI thread from service events.
        _ui = new Control();
        _ui.CreateControl();

        _rt = new CouchRuntime(loggerFactory);
        // Start off the UI thread: awaits inside (Kestrel, firewall via UAC) would otherwise resume on the blocked UI thread (deadlock).
        Task.Run(_rt.StartAsync).GetAwaiter().GetResult();

        _couchItem = new ToolStripMenuItem("", null, (_, _) => Activate(ModeId.Couch));
        _deskItem = new ToolStripMenuItem("", null, (_, _) => Activate(ModeId.Desk));
        var menu = new ContextMenuStrip();
        _openItem = new ToolStripMenuItem("", null, (_, _) => ShowWindow()) { Font = new Font(menu.Font, FontStyle.Bold) };
        _exitItem = new ToolStripMenuItem("", null, (_, _) => Exit());
        menu.Items.Add(_couchItem);
        menu.Items.Add(_deskItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_openItem);
        menu.Items.Add(_exitItem);

        _tray = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "Couch",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };

        _rt.Modes.Changed += () => _ui.BeginInvoke(UpdateTray);
        // A language change in the settings also rewrites the menu.
        _rt.Settings.Changed += () => _ui.BeginInvoke(UpdateTray);
        UpdateTray();

        // A second instance signals through a named event.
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
        _couchItem.Text = Texts.ModeName(ModeId.Couch);
        _deskItem.Text = Texts.ModeName(ModeId.Desk);
        _openItem.Text = Texts.TrayOpen;
        _exitItem.Text = Texts.TrayExit;
        var name = active is { } id ? Texts.ModeName(id) : Texts.TrayNoPreset;
        _tray.Text = busy ? Texts.TraySwitching : $"Couch – {name}";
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
        _tray.ShowBalloonTip(8000, Texts.PresetPartial(result.Mode),
            string.Join("\n", lines), ToolTipIcon.Warning);
    }

    private static string StepName(string step) => step switch
    {
        ModeService.StepDisplay => Texts.StepDisplay,
        ModeService.StepAudio => Texts.StepAudio,
        _ => Texts.StepSteam,
    };

    private void ShowWindow()
    {
        if (_exiting) return;
        if (_window is null || _window.IsDisposed)
        {
            _window = new MainWindow(_rt);
            _window.FormClosing += (_, e) =>
            {
                // Closing the window doesn't exit Couch, it only hides it to the tray.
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
        _log.LogInformation("Exiting");
        _tray.Visible = false;
        _window?.Close();
        try { Task.Run(_rt.StopAsync).Wait(TimeSpan.FromSeconds(5)); }
        catch (Exception ex) { _log.LogWarning(ex, "Stopping the servers failed"); }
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
