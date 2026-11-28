using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Couch.Host.Platform;

/// <summary>
/// A simple logger writing daily files to %APPDATA%\Couch\logs, keeping the last 7 days.
/// Deletes old files at startup and when the day changes; a single daily file is capped at <see cref="MaxFileBytes"/>.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private const long MaxFileBytes = 10 * 1024 * 1024;
    private const int KeepDays = 7;

    private readonly string _dir;
    private readonly LogLevel _min;
    private readonly object _gate = new();
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new();
    private StreamWriter? _writer;
    private DateOnly _day;
    private bool _full;

    public FileLoggerProvider(string dir, LogLevel min = LogLevel.Information)
    {
        _dir = dir;
        _min = min;
        Directory.CreateDirectory(dir);
        Cleanup();
    }

    public ILogger CreateLogger(string categoryName) => _loggers.GetOrAdd(categoryName, c => new FileLogger(this, c));

    private void Write(string category, LogLevel level, string message, Exception? ex)
    {
        var now = DateTime.Now;
        var sb = new StringBuilder()
            .Append(now.ToString("HH:mm:ss.fff")).Append(' ')
            .Append(LevelTag(level)).Append(' ')
            .Append(ShortCategory(category)).Append(": ")
            .Append(message);
        if (ex is not null) sb.AppendLine().Append(ex);

        lock (_gate)
        {
            try
            {
                var today = DateOnly.FromDateTime(now);
                if (_writer is null || today != _day)
                {
                    var newDay = _writer is not null;
                    _writer?.Dispose();
                    _day = today;
                    var path = Path.Combine(_dir, $"couch-{today:yyyyMMdd}.log");
                    _writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite), Encoding.UTF8) { AutoFlush = true };
                    _full = _writer.BaseStream.Position >= MaxFileBytes;
                    // The app can run in the notification area for weeks, cleaning up only at startup wouldn't be enough.
                    if (newDay) Cleanup();
                }
                if (_full) return;
                _writer.WriteLine(sb.ToString());
                if (_writer.BaseStream.Position >= MaxFileBytes)
                {
                    _full = true;
                    _writer.WriteLine($"{now:HH:mm:ss.fff} WRN FileLogger: Log reached {MaxFileBytes / (1024 * 1024)} MB, nothing more is written until the end of the day.");
                }
            }
            catch
            {
                // Logging must never crash the app.
            }
        }
    }

    private void Cleanup()
    {
        try
        {
            foreach (var f in Directory.GetFiles(_dir, "couch-*.log"))
                if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-KeepDays)) File.Delete(f);
        }
        catch { /* best effort */ }
    }

    private static string LevelTag(LogLevel l) => l switch
    {
        LogLevel.Trace => "TRC", LogLevel.Debug => "DBG", LogLevel.Information => "INF",
        LogLevel.Warning => "WRN", LogLevel.Error => "ERR", LogLevel.Critical => "CRT", _ => "   ",
    };

    private static string ShortCategory(string c)
    {
        var i = c.LastIndexOf('.');
        return i >= 0 ? c[(i + 1)..] : c;
    }

    public void Dispose()
    {
        lock (_gate) _writer?.Dispose();
    }

    private sealed class FileLogger(FileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= owner._min && logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            owner.Write(category, logLevel, formatter(state, exception), exception);
        }
    }
}
