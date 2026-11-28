using Couch.Core.Localization;
using Couch.Core.Services;
using Couch.Core.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using static Couch.Core.Windows.DisplayNative;

namespace Couch.Core.Windows;

/// <summary>
/// Switches the display topology via the CCD API (QueryDisplayConfig / SetDisplayConfig).
/// The monitor and the TV are recognized by their EDID name; the assignment can be overridden in the settings.
/// </summary>
public sealed class DisplayService : IDisplayService, IDisposable
{
    private readonly ISettingsStore _settings;
    private readonly ILogger _log;

    public event Action? Changed;

    public DisplayService(ISettingsStore settings, ILogger<DisplayService> log)
    {
        _settings = settings;
        _log = log;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => Changed?.Invoke();

    private sealed record Target(LUID Adapter, uint Id, string Name, string DevicePath, int OutputTechnology)
    {
        public (long, uint) Key => (Adapter.Value, Id);
    }

    public IReadOnlyList<DisplayInfo> GetDisplays()
    {
        try
        {
            var (paths, _) = Query(QDC_ALL_PATHS);
            var targets = AvailableTargets(paths);
            var active = ActiveTargetKeys();
            var (monitor, tv) = ResolveRoles(targets);
            return targets.Select(t => new DisplayInfo(t.DevicePath, t.Name, active.Contains(t.Key),
                monitor?.Key == t.Key, tv?.Key == t.Key)).ToList();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Listing displays failed");
            return [];
        }
    }

    public Task<StepOutcome> ApplyAsync(DisplayTarget target, CancellationToken ct = default) =>
        Task.Run(() => Apply(target), ct);

    private StepOutcome Apply(DisplayTarget target)
    {
        var (allPaths, _) = Query(QDC_ALL_PATHS);
        var targets = AvailableTargets(allPaths);
        var (monitor, tv) = ResolveRoles(targets);

        if (target is DisplayTarget.Monitor or DisplayTarget.Both && monitor is null)
            return StepOutcome.Fail(Texts.MonitorMissing);
        if (target is DisplayTarget.Tv or DisplayTarget.Both && tv is null)
            return StepOutcome.Fail(Texts.TvMissing);

        var desired = target switch
        {
            DisplayTarget.Monitor => new List<Target> { monitor! },
            DisplayTarget.Tv => [tv!],
            _ => [monitor!, tv!],
        };
        var desiredKeys = desired.Select(t => t.Key).ToHashSet();

        if (ActiveTargetKeys().SetEquals(desiredKeys))
            return StepOutcome.Already();

        var newPaths = BuildPaths(allPaths, desired);
        if (newPaths is null)
            return StepOutcome.Fail(Texts.DisplayNoConfig);

        // 1) Topology from the Windows database: keeps the resolution and refresh rate the user set for it.
        var rc = SetDisplayConfig((uint)newPaths.Length, newPaths, 0, null,
            SDC_APPLY | SDC_TOPOLOGY_SUPPLIED | SDC_ALLOW_PATH_ORDER_CHANGES);
        if (rc != ERROR_SUCCESS)
        {
            _log.LogInformation("SetDisplayConfig(TOPOLOGY_SUPPLIED) returned {Code}, trying a custom configuration", rc);
            // 2) The database has no record for the topology: let Windows compute the modes and save it.
            rc = SetDisplayConfig((uint)newPaths.Length, newPaths, 0, null,
                SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES | SDC_SAVE_TO_DATABASE);
        }
        if (rc != ERROR_SUCCESS && target == DisplayTarget.Both)
        {
            _log.LogInformation("SetDisplayConfig(USE_SUPPLIED) returned {Code}, trying TOPOLOGY_EXTEND", rc);
            rc = SetDisplayConfig(0, null, 0, null, SDC_APPLY | SDC_TOPOLOGY_EXTEND);
        }
        if (rc != ERROR_SUCCESS)
            return StepOutcome.Fail(Texts.DisplayRefused((int)rc));

        var now = ActiveTargetKeys();
        if (!now.SetEquals(desiredKeys))
        {
            // After switching, the change may take a moment to take effect.
            Thread.Sleep(500);
            now = ActiveTargetKeys();
        }
        return now.SetEquals(desiredKeys)
            ? StepOutcome.Done()
            : StepOutcome.Fail(Texts.DisplayMismatch);
    }

    /// <summary>For each requested target, picks one path with a free source and marks it active.</summary>
    private static DISPLAYCONFIG_PATH_INFO[]? BuildPaths(DISPLAYCONFIG_PATH_INFO[] all, List<Target> desired)
    {
        var result = new List<DISPLAYCONFIG_PATH_INFO>();
        var usedSources = new HashSet<(long, uint)>();
        foreach (var t in desired)
        {
            var candidates = all
                .Where(p => p.targetInfo.adapterId.Value == t.Adapter.Value && p.targetInfo.id == t.Id)
                .OrderByDescending(p => (p.flags & DISPLAYCONFIG_PATH_ACTIVE) != 0)
                .ToList();
            var pick = candidates.Cast<DISPLAYCONFIG_PATH_INFO?>()
                .FirstOrDefault(p => !usedSources.Contains((p!.Value.sourceInfo.adapterId.Value, p.Value.sourceInfo.id)));
            if (pick is null) return null;

            var path = pick.Value;
            usedSources.Add((path.sourceInfo.adapterId.Value, path.sourceInfo.id));
            path.flags |= DISPLAYCONFIG_PATH_ACTIVE;
            path.sourceInfo.modeInfoIdx = DISPLAYCONFIG_PATH_MODE_IDX_INVALID;
            path.targetInfo.modeInfoIdx = DISPLAYCONFIG_PATH_MODE_IDX_INVALID;
            result.Add(path);
        }
        return result.ToArray();
    }

    private (Target? Monitor, Target? Tv) ResolveRoles(IReadOnlyList<Target> targets)
    {
        var dev = _settings.Current.Devices;
        Target? Find(string? path) => path is null ? null
            : targets.FirstOrDefault(t => string.Equals(t.DevicePath, path, StringComparison.OrdinalIgnoreCase));

        var tv = Find(dev.TvPath)
            ?? (dev.TvPath is null ? targets.FirstOrDefault(LooksLikeTv) : null);
        var monitor = Find(dev.MonitorPath)
            ?? (dev.MonitorPath is null
                ? targets.FirstOrDefault(t => t != tv && t.Name.Contains("ULTRAGEAR", StringComparison.OrdinalIgnoreCase))
                  ?? targets.FirstOrDefault(t => t != tv)
                : null);
        if (tv == monitor) tv = null;
        return (monitor, tv);
    }

    private static bool LooksLikeTv(Target t) =>
        t.Name.Contains("SAMSUNG", StringComparison.OrdinalIgnoreCase)
        || t.Name.Contains("TV", StringComparison.Ordinal);

    private static List<Target> AvailableTargets(DISPLAYCONFIG_PATH_INFO[] paths)
    {
        var seen = new HashSet<(long, uint)>();
        var list = new List<Target>();
        foreach (var p in paths)
        {
            if (p.targetInfo.targetAvailable == 0) continue;
            var key = (p.targetInfo.adapterId.Value, p.targetInfo.id);
            if (!seen.Add(key)) continue;
            var name = GetTargetName(p.targetInfo.adapterId, p.targetInfo.id);
            if (name is null || string.IsNullOrEmpty(name.Value.monitorDevicePath)) continue;
            var friendly = string.IsNullOrWhiteSpace(name.Value.monitorFriendlyDeviceName) ? "Displej" : name.Value.monitorFriendlyDeviceName;
            list.Add(new Target(p.targetInfo.adapterId, p.targetInfo.id, friendly, name.Value.monitorDevicePath, p.targetInfo.outputTechnology));
        }
        return list;
    }

    private static HashSet<(long, uint)> ActiveTargetKeys()
    {
        var (paths, _) = Query(QDC_ONLY_ACTIVE_PATHS);
        return paths.Where(p => (p.flags & DISPLAYCONFIG_PATH_ACTIVE) != 0)
            .Select(p => (p.targetInfo.adapterId.Value, p.targetInfo.id)).ToHashSet();
    }

    private static DISPLAYCONFIG_TARGET_DEVICE_NAME? GetTargetName(LUID adapter, uint id)
    {
        var req = new DISPLAYCONFIG_TARGET_DEVICE_NAME
        {
            header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
            {
                type = DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                size = System.Runtime.InteropServices.Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
                adapterId = adapter,
                id = id,
            },
            monitorFriendlyDeviceName = "",
            monitorDevicePath = "",
        };
        return DisplayConfigGetDeviceInfo(ref req) == ERROR_SUCCESS ? req : null;
    }

    private static (DISPLAYCONFIG_PATH_INFO[] Paths, DISPLAYCONFIG_MODE_INFO[] Modes) Query(uint flags)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var rc = GetDisplayConfigBufferSizes(flags, out var np, out var nm);
            if (rc != ERROR_SUCCESS) throw new InvalidOperationException($"GetDisplayConfigBufferSizes: {rc}");
            var paths = new DISPLAYCONFIG_PATH_INFO[np];
            var modes = new DISPLAYCONFIG_MODE_INFO[nm];
            rc = QueryDisplayConfig(flags, ref np, paths, ref nm, modes, IntPtr.Zero);
            // The configuration may have changed between the two calls: try again.
            if (rc == ERROR_INSUFFICIENT_BUFFER) continue;
            if (rc != ERROR_SUCCESS) throw new InvalidOperationException($"QueryDisplayConfig: {rc}");
            return (paths[..(int)np], modes[..(int)nm]);
        }
        throw new InvalidOperationException("QueryDisplayConfig: the configuration keeps changing");
    }

    public void Dispose() => SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
}
