using System.Reflection;
using Couch.Core.Settings;
using Couch.Devices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Couch.Core.Devices;

/// <summary>A built-in plugin or one found in the plugin folder.</summary>
/// <param name="Folder">The plugin's folder; null for a built-in plugin.</param>
/// <param name="BuiltIn">Compiled into Couch.exe: on unless the user turned it off.</param>
/// <param name="Kinds">Device kinds from the manifest, for the icon.</param>
/// <param name="Error">Why the manifest can't be read or the enabled plugin didn't load.</param>
public sealed record PluginInfo(string Id, string Name, string Version, string? Description, string? Author, string? Folder,
    bool BuiltIn, IReadOnlyList<DeviceKind> Kinds, bool Enabled, bool Loaded, string? Error);

/// <summary>
/// Manages the device plugins. Built-in plugins are part of Couch.exe and run unless the user turns them off
/// (<see cref="PluginSettings.Disabled"/>). Community plugins sit in the user's plugin folder (one subfolder with
/// plugin.json each) and run only once the user enables them (<see cref="PluginSettings.Enabled"/>); until then none of
/// their code is loaded. <see cref="Rescan"/> reads the folder again and reloads the enabled community plugins.
/// </summary>
public sealed class PluginManager : IDisposable
{
    private sealed record Found(PluginManifest? Manifest, string? Folder, Assembly? BuiltIn, string? Error);

    private readonly List<Found> _builtIn = [];
    private readonly ISettingsStore _settings;
    private readonly ILoggerFactory _loggers;
    private readonly ILogger _log;
    private readonly object _gate = new();
    private readonly Dictionary<string, (IDevicePlugin Plugin, PluginLoadContext? Context)> _loaded = [];
    private readonly Dictionary<string, string> _errors = [];
    private List<Found> _found = [];
    private IReadOnlyList<PluginInfo> _plugins = [];

    /// <summary>Folder the user puts community plugins in.</summary>
    public string UserDirectory { get; }

    /// <summary>The loaded plugins changed.</summary>
    public event Action<IReadOnlyList<IDevicePlugin>>? ActiveChanged;

    /// <summary>Anything in <see cref="Plugins"/> changed.</summary>
    public event Action? Changed;

    /// <param name="builtIn">Plugin assemblies compiled into Couch, each with an embedded plugin.json.</param>
    public PluginManager(string userDirectory, IEnumerable<Assembly> builtIn, ISettingsStore settings, ILoggerFactory? loggers = null)
    {
        UserDirectory = userDirectory;
        _settings = settings;
        _loggers = loggers ?? NullLoggerFactory.Instance;
        _log = _loggers.CreateLogger<PluginManager>();
        foreach (var assembly in builtIn)
        {
            var (manifest, error) = PluginManifest.Read(assembly);
            if (manifest is null) _log.LogError("Built-in plugin {Assembly} skipped: {Error}", assembly.GetName().Name, error);
            else if (_builtIn.Any(b => b.Manifest!.Id == manifest.Id)) _log.LogError("Built-in plugin id {Id} is used twice", manifest.Id);
            else _builtIn.Add(new Found(manifest, null, assembly, null));
        }
        Scan();
        Apply(reload: false);
        _settings.Changed += OnSettingsChanged;
    }

    public IReadOnlyList<PluginInfo> Plugins { get { lock (_gate) return _plugins; } }

    public IReadOnlyList<IDevicePlugin> Active { get { lock (_gate) return _loaded.Values.Select(l => l.Plugin).OrderBy(p => p.Id, StringComparer.Ordinal).ToList(); } }

    /// <summary>Reads the folder again and reloads every enabled community plugin, so new and replaced files take effect.</summary>
    public void Rescan()
    {
        Scan();
        Apply(reload: true);
    }

    private void OnSettingsChanged() => Apply(reload: false);

    private void Scan()
    {
        var found = new Dictionary<string, Found>();
        var broken = new List<Found>();
        if (Directory.Exists(UserDirectory))
        {
            foreach (var folder in Directory.EnumerateDirectories(UserDirectory).Order(StringComparer.OrdinalIgnoreCase))
            {
                var (manifest, error) = PluginManifest.Read(folder);
                if (manifest is not null)
                {
                    var other = _builtIn.FirstOrDefault(b => b.Manifest!.Id == manifest.Id)?.Manifest?.Name
                        ?? (found.TryGetValue(manifest.Id, out var f) ? Path.GetFileName(f.Folder) : null);
                    if (other is not null) error = $"id \"{manifest.Id}\" is already used by {other}";
                }
                if (error is not null)
                {
                    _log.LogWarning("Plugin folder {Folder} skipped: {Error}", folder, error);
                    broken.Add(new Found(null, folder, null, error));
                    continue;
                }
                found[manifest!.Id] = new Found(manifest, folder, null, null);
            }
        }
        lock (_gate) _found = [.. _builtIn, .. found.Values, .. broken];
    }

    private static bool IsEnabled(Found f, PluginSettings s) =>
        f.Manifest is { } m && (f.BuiltIn is not null ? !s.Disabled.Contains(m.Id) : s.Enabled.Contains(m.Id));

    /// <summary>Loads the enabled plugins and unloads the rest; with <paramref name="reload"/> also reloads the loaded community ones.</summary>
    private void Apply(bool reload)
    {
        var settings = _settings.Current.Plugins;
        bool activeChanged = false;
        lock (_gate)
        {
            var wanted = _found.Where(f => IsEnabled(f, settings)).ToDictionary(f => f.Manifest!.Id);
            bool Stale(string id) => !wanted.TryGetValue(id, out var f) || (reload && f.BuiltIn is null);
            foreach (var id in _loaded.Keys.Where(Stale).ToList())
            {
                Unload(id);
                activeChanged = true;
            }
            foreach (var id in _errors.Keys.Where(Stale).ToList())
                _errors.Remove(id);
            foreach (var (id, f) in wanted)
            {
                if (_loaded.ContainsKey(id) || _errors.ContainsKey(id)) continue;
                try
                {
                    var (plugin, context) = f.BuiltIn is { } assembly
                        ? (PluginLoader.Create(assembly).FirstOrDefault(p => p.Id == id)
                            ?? throw new InvalidOperationException($"{assembly.GetName().Name} has no public IDevicePlugin with id \"{id}\""), null)
                        : PluginLoader.Load(f.Folder!, f.Manifest!);
                    plugin.Initialize(_loggers.CreateLogger($"Plugin.{id}"));
                    _loaded[id] = (plugin, context);
                    activeChanged = true;
                    _log.LogInformation("Plugin {Id} {Version} loaded from {Source}", id, f.Manifest!.Version, f.Folder ?? "Couch.exe");
                }
                catch (Exception ex)
                {
                    _errors[id] = ex.Message;
                    _log.LogError(ex, "Plugin {Id} failed to load", id);
                }
            }
            _plugins = _found
                .Select(f => f.Manifest is { } m
                    ? new PluginInfo(m.Id, m.Name, m.Version, m.Description, m.Author, f.Folder, f.BuiltIn is not null, m.Kinds ?? [],
                        IsEnabled(f, settings), _loaded.ContainsKey(m.Id), _errors.GetValueOrDefault(m.Id))
                    : new PluginInfo("", Path.GetFileName(f.Folder)!, "", null, null, f.Folder, false, [], false, false, f.Error))
                .OrderBy(p => !p.BuiltIn)
                .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        if (activeChanged) ActiveChanged?.Invoke(Active);
        Changed?.Invoke();
    }

    private void Unload(string id)
    {
        var (_, context) = _loaded[id];
        _loaded.Remove(id);
        context?.Unload(); // memory is freed once nothing references the plugin's types
        _log.LogInformation("Plugin {Id} unloaded", id);
    }

    public void Dispose() => _settings.Changed -= OnSettingsChanged;
}
