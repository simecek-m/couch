using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Couch.Core.Settings;

public interface ISettingsStore
{
    /// <summary>A copy of the current settings.</summary>
    CouchSettings Current { get; }

    /// <summary>Modifies the settings under a lock, saves them and announces the change.</summary>
    void Update(Action<CouchSettings> change);

    event Action? Changed;
}

/// <summary>Settings in a JSON file with atomic writes (temporary file + rename).</summary>
public sealed class SettingsStore : ISettingsStore
{
    private readonly string _path;
    private readonly ILogger _log;
    private readonly object _gate = new();
    private CouchSettings _settings;

    public event Action? Changed;

    public SettingsStore(string path, ILogger<SettingsStore>? log = null)
    {
        _path = path;
        _log = (ILogger?)log ?? NullLogger.Instance;
        _settings = Load();
    }

    /// <summary>%APPDATA%\Couch; for development and tests it can be redirected with the COUCH_DATA_DIR variable.</summary>
    public static string DefaultDirectory =>
        Environment.GetEnvironmentVariable("COUCH_DATA_DIR") is { Length: > 0 } dir
            ? dir
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Couch");

    /// <summary>Folder with daily logs (%APPDATA%\Couch\logs).</summary>
    public static string LogDirectory => Path.Combine(DefaultDirectory, "logs");

    public CouchSettings Current
    {
        get { lock (_gate) return _settings.Clone(); }
    }

    public void Update(Action<CouchSettings> change)
    {
        lock (_gate)
        {
            var copy = _settings.Clone();
            change(copy);
            copy.Normalize();
            Save(copy);
            _settings = copy;
        }
        Changed?.Invoke();
    }

    private CouchSettings Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var json = File.ReadAllText(_path);
                var s = JsonSerializer.Deserialize<CouchSettings>(json, CouchJson.Options) ?? new CouchSettings();
                if (s.SchemaVersion > CouchSettings.CurrentSchemaVersion)
                    _log.LogWarning("Settings have a newer schema version {Version}, loading what is known.", s.SchemaVersion);
                s.Normalize();
                return s;
            }
        }
        catch (Exception ex)
        {
            // Don't blindly overwrite a corrupted file: set it aside so it can be recovered.
            _log.LogError(ex, "Settings {Path} can't be loaded, using defaults.", _path);
            try { File.Copy(_path, _path + ".broken", overwrite: true); } catch { /* best effort */ }
        }
        var fresh = new CouchSettings();
        fresh.Normalize();
        return fresh;
    }

    private void Save(CouchSettings s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, CouchJson.Options));
        File.Move(tmp, _path, overwrite: true);
    }
}

/// <summary>In-memory settings (tests).</summary>
public sealed class InMemorySettingsStore : ISettingsStore
{
    private readonly object _gate = new();
    private CouchSettings _settings;

    public InMemorySettingsStore(CouchSettings? initial = null)
    {
        _settings = initial ?? new CouchSettings();
        _settings.Normalize();
    }

    public event Action? Changed;

    public CouchSettings Current { get { lock (_gate) return _settings.Clone(); } }

    public void Update(Action<CouchSettings> change)
    {
        lock (_gate)
        {
            var copy = _settings.Clone();
            change(copy);
            copy.Normalize();
            _settings = copy;
        }
        Changed?.Invoke();
    }
}
