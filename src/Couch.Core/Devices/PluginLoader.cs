using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Couch.Devices;

namespace Couch.Core.Devices;

/// <summary>
/// <c>plugin.json</c> in a plugin folder. Read without running any of the plugin's code, so a disabled plugin stays inert.
/// </summary>
/// <param name="Assembly">File name of the plugin's assembly in the same folder (not needed by a built-in plugin).</param>
/// <param name="Kinds">Kinds of devices the plugin handles; the UI shows the first one's icon. Optional.</param>
public sealed record PluginManifest(string Id, string Name, string Version, string Assembly, string? Description = null, string? Author = null,
    IReadOnlyList<DeviceKind>? Kinds = null)
{
    public const string FileName = "plugin.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>The manifest of <paramref name="folder"/>, or an error message.</summary>
    public static (PluginManifest? Manifest, string? Error) Read(string folder)
    {
        var path = Path.Combine(folder, FileName);
        if (!File.Exists(path)) return (null, $"{FileName} is missing");
        return Parse(File.ReadAllText(path), requireAssembly: true);
    }

    /// <summary>The manifest a built-in plugin embeds as the resource <c>plugin.json</c>.</summary>
    public static (PluginManifest? Manifest, string? Error) Read(Assembly assembly)
    {
        using var stream = assembly.GetManifestResourceStream(FileName);
        if (stream is null) return (null, $"{assembly.GetName().Name} has no embedded {FileName}");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd(), requireAssembly: false);
    }

    internal static (PluginManifest? Manifest, string? Error) Parse(string json, bool requireAssembly)
    {
        try
        {
            var m = JsonSerializer.Deserialize<PluginManifest>(json, Json);
            if (m is null) return (null, $"{FileName} is empty");
            if (string.IsNullOrEmpty(m.Id) || !PluginLoader.IdPattern().IsMatch(m.Id)) return (null, "id must be lowercase letters, digits and dashes");
            if (string.IsNullOrWhiteSpace(m.Name)) return (null, "name is missing");
            if (requireAssembly && (string.IsNullOrEmpty(m.Assembly) || Path.GetFileName(m.Assembly) != m.Assembly || !m.Assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                return (null, "assembly must be a .dll file name in the plugin folder");
            return (m with { Version = string.IsNullOrWhiteSpace(m.Version) ? "?" : m.Version, Assembly = m.Assembly ?? "", Kinds = m.Kinds ?? [] }, null);
        }
        catch (JsonException ex)
        {
            return (null, $"{FileName} is not valid JSON: {ex.Message}");
        }
    }
}

/// <summary>Loads a plugin's assembly into its own context and creates the plugin.</summary>
public static partial class PluginLoader
{
    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,39}$")]
    internal static partial Regex IdPattern();

    /// <summary>
    /// Loads the manifest's assembly from <paramref name="folder"/> and creates the plugin with the manifest's id.
    /// The files are read into memory, so the folder stays unlocked and a plugin can be replaced while Couch runs.
    /// </summary>
    public static (IDevicePlugin Plugin, PluginLoadContext Context) Load(string folder, PluginManifest manifest)
    {
        var context = new PluginLoadContext(folder, manifest.Id);
        try
        {
            var assembly = context.LoadFile(Path.Combine(folder, manifest.Assembly));
            var plugin = Create(assembly).FirstOrDefault(p => p.Id == manifest.Id)
                ?? throw new InvalidOperationException($"{manifest.Assembly} has no public IDevicePlugin with id \"{manifest.Id}\"");
            return (plugin, context);
        }
        catch
        {
            context.Unload();
            throw;
        }
    }

    /// <summary>Every public, non-abstract <see cref="IDevicePlugin"/> with a parameterless constructor in the assembly.</summary>
    public static IEnumerable<IDevicePlugin> Create(Assembly assembly) =>
        SafeTypes(assembly)
            .Where(t => t is { IsClass: true, IsAbstract: false, IsPublic: true } && typeof(IDevicePlugin).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null)
            .Select(t => (IDevicePlugin)Activator.CreateInstance(t)!);

    private static IEnumerable<Type> SafeTypes(Assembly a)
    {
        try { return a.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.OfType<Type>(); }
    }
}

/// <summary>
/// A collectible context for one plugin. The plugin SDK and the logging abstractions come from Couch itself, so the
/// plugin's types match Couch's; anything else the plugin brings is loaded from its folder.
/// </summary>
public sealed class PluginLoadContext(string folder, string id) : AssemblyLoadContext($"plugin:{id}", isCollectible: true)
{
    private static readonly string[] Shared = ["Couch.Devices", "Microsoft.Extensions.Logging.Abstractions", "Microsoft.Extensions.DependencyInjection.Abstractions"];

    public Assembly LoadFile(string path)
    {
        using var stream = new MemoryStream(File.ReadAllBytes(path));
        return LoadFromStream(stream);
    }

    protected override Assembly? Load(AssemblyName name)
    {
        if (name.Name is null || Shared.Contains(name.Name)) return null; // from Couch
        var path = Path.Combine(folder, name.Name + ".dll");
        return File.Exists(path) ? LoadFile(path) : null;
    }
}
