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
        // Jedna instance: druhé spuštění jen otevře okno první instance.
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
                catch (WaitHandleCannotBeOpenedException) { /* první instance ještě startuje */ }
            }
            return 0;
        }

        ApplicationConfiguration.Initialize();

        var logDir = Path.Combine(SettingsStore.DefaultDirectory, "logs");
        using var fileLogs = new FileLoggerProvider(logDir);
        using var loggerFactory = LoggerFactory.Create(b =>
        {
            b.SetMinimumLevel(LogLevel.Information);
            b.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
            b.AddFilter("Microsoft.Hosting", LogLevel.Warning);
            b.AddProvider(fileLogs);
        });
        var log = loggerFactory.CreateLogger("Couch");
        log.LogInformation("Couch startuje ({Args})", string.Join(' ', args));

        Application.ThreadException += (_, e) => log.LogError(e.Exception, "Neošetřená výjimka v UI");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.LogCritical(e.ExceptionObject as Exception, "Neošetřená výjimka");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.LogError(e.Exception, "Nesledovaná výjimka v úloze");
            e.SetObserved();
        };

        try
        {
            using var context = new CouchApp(loggerFactory, startHidden: args.Contains(Autostart.TrayArg));
            Application.Run(context);
            log.LogInformation("Couch končí");
            return 0;
        }
        catch (Exception ex)
        {
            log.LogCritical(ex, "Couch se nepodařilo spustit");
            MessageBox.Show($"Couch se nepodařilo spustit:\n\n{ex.Message}\n\nPodrobnosti jsou v {logDir}.", "Couch",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
