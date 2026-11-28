using System.Diagnostics;
using Couch.Core.Localization;
using Couch.Host.Platform;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Couch.Host;

/// <summary>Main window: WebView2 with the React app from the local interface.</summary>
internal sealed class MainWindow : Form
{
    private static readonly Color Background = Color.FromArgb(0x08, 0x09, 0x0B);

    private readonly CouchRuntime _rt;
    private readonly ILogger _log;
    private readonly WebView2 _web;
    private readonly string _origin;

    public MainWindow(CouchRuntime rt)
    {
        _rt = rt;
        _log = rt.LoggerFactory.CreateLogger<MainWindow>();
        _origin = $"http://127.0.0.1:{rt.Local.Port}";

        SuspendLayout();
        Text = "Couch";
        Icon = CouchApp.LoadIcon();
        BackColor = Background;
        StartPosition = FormStartPosition.CenterScreen;
        // The sizes below are in logical pixels (96 DPI); WinForms scales them to the current DPI.
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1280, 860);
        MinimumSize = new Size(760, 600);

        _web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Background };
        Controls.Add(_web);
        ResumeLayout(false);
    }

    /// <summary>After DPI scaling, the window must not exceed the monitor's work area.</summary>
    private void FitToWorkingArea()
    {
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        var w = Math.Min(Width, area.Width);
        var h = Math.Min(Height, area.Height);
        if (w == Width && h == Height) return;
        Size = new Size(w, h);
        Location = new Point(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Dwm.UseDarkTitleBar(Handle);
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitToWorkingArea();
        try
        {
            await InitWebView();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            _log.LogError("WebView2 runtime is missing");
            var r = MessageBox.Show(this,
                Texts.WebViewMissing,
                "Couch", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r == DialogResult.Yes) OpenExternal("https://developer.microsoft.com/microsoft-edge/webview2/");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "WebView2 initialization failed");
            MessageBox.Show(this, Texts.WindowFailed(ex.Message), "Couch", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task InitWebView()
    {
        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Couch", "WebView2");
        var env = await CoreWebView2Environment.CreateAsync(userDataFolder: dataDir);
        await _web.EnsureCoreWebView2Async(env);
        var core = _web.CoreWebView2;

        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
#if !DEBUG
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
#endif

        // Only our page gets the local token; it is never stored.
        await core.AddScriptToExecuteOnDocumentCreatedAsync(
            $"if (location.origin === '{_origin}') {{ window.__COUCH__ = {{ token: '{_rt.LocalToken}' }}; }}");

        // The window may show only the local interface; open other links in the browser.
        core.NavigationStarting += (_, a) =>
        {
            if (a.Uri.StartsWith(_origin + "/", StringComparison.Ordinal)) return;
            a.Cancel = true;
            OpenExternal(a.Uri);
        };
        core.NewWindowRequested += (_, a) =>
        {
            a.Handled = true;
            OpenExternal(a.Uri);
        };

        core.Navigate($"{_origin}/app/");
    }

    private void OpenExternal(string uri)
    {
        if (!uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return;
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { _log.LogWarning(ex, "Can't open the link"); }
    }

    public void ShowAndActivate()
    {
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
    }
}
