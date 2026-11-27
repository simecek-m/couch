using System.Diagnostics;
using Couch.Host.Platform;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Couch.Host;

/// <summary>Hlavní okno: WebView2 s React aplikací z lokálního rozhraní.</summary>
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
        // Rozměry níže jsou v logických pixelech (96 DPI); WinForms je přepočítá na aktuální DPI.
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1280, 860);
        MinimumSize = new Size(760, 600);

        _web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Background };
        Controls.Add(_web);
        ResumeLayout(false);
    }

    /// <summary>Po přepočtu na DPI okno nesmí přesáhnout pracovní plochu monitoru.</summary>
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
            _log.LogError("WebView2 runtime chybí");
            var r = MessageBox.Show(this,
                "Couch potřebuje Microsoft Edge WebView2 Runtime, který na tomto PC chybí.\n\nOtevřít stránku pro stažení?",
                "Couch", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r == DialogResult.Yes) OpenExternal("https://developer.microsoft.com/microsoft-edge/webview2/");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Inicializace WebView2 selhala");
            MessageBox.Show(this, $"Okno Couche nejde zobrazit: {ex.Message}", "Couch", MessageBoxButtons.OK, MessageBoxIcon.Error);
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

        // Lokální token dostane jen naše stránka; nikam se neukládá.
        await core.AddScriptToExecuteOnDocumentCreatedAsync(
            $"if (location.origin === '{_origin}') {{ window.__COUCH__ = {{ token: '{_rt.LocalToken}' }}; }}");

        // Okno smí zobrazit jen lokální rozhraní; ostatní odkazy otevřít v prohlížeči.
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
        catch (Exception ex) { _log.LogWarning(ex, "Odkaz nejde otevřít"); }
    }

    public void ShowAndActivate()
    {
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
    }
}
