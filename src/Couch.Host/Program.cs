using Couch.Core.Localization;
using Couch.Core.Settings;
using Couch.Host.Platform;
using Microsoft.Extensions.Logging;

namespace Couch.Host;

internal static class Program
{
    private const string MutexName = @"Local\Couch.SingleInstance";
    internal const string ShowEventName = @"Local\Couch.ShowWindow";

    [STAThread]
    private static int Main(string[] args)
    {
        // Single instance: a second launch only opens the first instance's window.
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out var isFirst);
        if (!isFirst)
        {
            if (!args.Contains(Autostart.TrayArg))
            {
                try
                {
                    using var show = EventWaitHandle.OpenExisting(ShowEventName);
                    show.Set();
                }
                catch (WaitHandleCannotBeOpenedException) { /* the first instance is still starting */ }
            }
            return 0;
        }

        ApplicationConfiguration.Initialize();

        var logDir = SettingsStore.LogDirectory;
        using var fileLogs = new FileLoggerProvider(logDir);
        using var loggerFactory = LoggerFactory.Create(b =>
        {
            b.SetMinimumLevel(LogLevel.Information);
            b.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
            b.AddFilter("Microsoft.Hosting", LogLevel.Warning);
            b.AddProvider(fileLogs);
        });
        var log = loggerFactory.CreateLogger("Couch");
        log.LogInformation("Couch starting ({Args})", string.Join(' ', args));

        Application.ThreadException += (_, e) => log.LogError(e.Exception, "Unhandled exception in the UI");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.LogCritical(e.ExceptionObject as Exception, "Unhandled exception");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.LogError(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };

        try
        {
            using var context = new CouchApp(loggerFactory, startHidden: args.Contains(Autostart.TrayArg));
            Application.Run(context);
            log.LogInformation("Couch is exiting");
            return 0;
        }
        catch (Exception ex)
        {
            log.LogCritical(ex, "Couch failed to start");
            MessageBox.Show(Texts.StartFailed(ex.Message, logDir), "Couch",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
