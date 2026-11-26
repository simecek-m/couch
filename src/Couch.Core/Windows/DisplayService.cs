using Couch.Core.Services;
using Couch.Core.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using static Couch.Core.Windows.DisplayNative;

namespace Couch.Core.Windows;

/// <summary>
/// Přepíná topologii displejů přes CCD API (QueryDisplayConfig / SetDisplayConfig).
/// Monitor a TV se rozpoznají podle názvu z EDID, přiřazení jde přepsat v nastavení.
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
            _log.LogError(ex, "Výpis displejů selhal");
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
            return StepOutcome.Fail("Monitor není připojený. Zkontroluj kabel nebo přiřazení v Nastavení.");
        if (target is DisplayTarget.Tv or DisplayTarget.Both && tv is null)
            return StepOutcome.Fail("TV není připojená nebo zapnutá. Zapni ji a zkus to znovu.");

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
            return StepOutcome.Fail("Pro požadované displeje nejde sestavit konfiguraci (málo výstupů grafiky?).");

        // 1) Topologie z databáze Windows: zachová rozlišení a obnovovací frekvenci, kterou pro ni uživatel nastavil.
        var rc = SetDisplayConfig((uint)newPaths.Length, newPaths, 0, null,
            SDC_APPLY | SDC_TOPOLOGY_SUPPLIED | SDC_ALLOW_PATH_ORDER_CHANGES);
        if (rc != ERROR_SUCCESS)
        {
            _log.LogInformation("SetDisplayConfig(TOPOLOGY_SUPPLIED) vrátil {Code}, zkouším vlastní konfiguraci", rc);
            // 2) Pro topologii v databázi není záznam: nechat Windows dopočítat režimy a uložit ji.
            rc = SetDisplayConfig((uint)newPaths.Length, newPaths, 0, null,
                SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES | SDC_SAVE_TO_DATABASE);
        }
        if (rc != ERROR_SUCCESS && target == DisplayTarget.Both)
        {
            _log.LogInformation("SetDisplayConfig(USE_SUPPLIED) vrátil {Code}, zkouším TOPOLOGY_EXTEND", rc);
            rc = SetDisplayConfig(0, null, 0, null, SDC_APPLY | SDC_TOPOLOGY_EXTEND);
        }
        if (rc != ERROR_SUCCESS)
            return StepOutcome.Fail($"Windows odmítl přepnout displeje (kód {rc}).");

        var now = ActiveTargetKeys();
        if (!now.SetEquals(desiredKeys))
        {
            // Po přepnutí může chvíli trvat, než se změna projeví.
            Thread.Sleep(500);
            now = ActiveTargetKeys();
        }
        return now.SetEquals(desiredKeys)
            ? StepOutcome.Done()
            : StepOutcome.Fail("Přepnutí proběhlo, ale aktivní displeje neodpovídají. Je TV na správném vstupu?");
    }

    /// <summary>Pro každý požadovaný cíl vybere jednu cestu s volným zdrojem a označí ji jako aktivní.</summary>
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
            // Mezi dvěma voláními se konfigurace mohla změnit: zkusit znovu.
            if (rc == ERROR_INSUFFICIENT_BUFFER) continue;
            if (rc != ERROR_SUCCESS) throw new InvalidOperationException($"QueryDisplayConfig: {rc}");
            return (paths[..(int)np], modes[..(int)nm]);
        }
        throw new InvalidOperationException("QueryDisplayConfig: konfigurace se pořád mění");
    }

    public void Dispose() => SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
}
