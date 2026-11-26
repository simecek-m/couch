using Couch.Core.Services;
using Couch.Core.Settings;
using Microsoft.Extensions.Logging;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Couch.Core.Windows;

/// <summary>
/// Výstupní zvuková zařízení, výchozí výstup a hlasitost přes Core Audio (NAudio).
/// Změny hlasitosti a výchozího zařízení hlásí callbacky, žádné dotazování.
/// </summary>
public sealed class AudioService : IAudioService, IMMNotificationClient, IDisposable
{
    private static readonly TimeSpan DeviceWait = TimeSpan.FromSeconds(10);

    private readonly ISettingsStore _settings;
    private readonly ILogger _log;
    private readonly object _gate = new();
    private readonly MMDeviceEnumerator _enumerator;
    private MMDevice? _volumeDevice;
    private int _rebindPending;

    public event Action? VolumeChanged;
    public event Action? DevicesChanged;

    public AudioService(ISettingsStore settings, ILogger<AudioService> log)
    {
        _settings = settings;
        _log = log;
        // Core Audio objekty vytvářet ve vlákně MTA (hlavní vlákno WinForms je STA).
        _enumerator = Task.Run(() => new MMDeviceEnumerator()).GetAwaiter().GetResult();
        _enumerator.RegisterEndpointNotificationCallback(this);
        Task.Run(BindVolume).GetAwaiter().GetResult();
    }

    public IReadOnlyList<AudioOutput> GetOutputs()
    {
        lock (_gate)
        {
            try
            {
                var devices = ActiveDevices();
                var defaultId = DefaultId();
                var (hp, tv) = ResolveRoles(devices);
                return devices.Select(d => new AudioOutput(d.Id, d.Name, d.Id == defaultId, d.Id == hp?.Id, d.Id == tv?.Id)).ToList();
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Výpis zvukových zařízení selhal");
                return [];
            }
        }
    }

    public Task<StepOutcome> SetDefaultOutputAsync(AudioTarget target, CancellationToken ct = default) =>
        Task.Run(async () =>
        {
            var deadline = DateTime.UtcNow + DeviceWait;
            while (true)
            {
                Dev? dev;
                string? defaultId;
                lock (_gate)
                {
                    var devices = ActiveDevices();
                    var (hp, tv) = ResolveRoles(devices);
                    dev = target == AudioTarget.Tv ? tv : hp;
                    defaultId = DefaultId();
                }

                if (dev is not null)
                {
                    if (dev.Id == defaultId) return StepOutcome.Already(dev.Name);
                    lock (_gate) PolicyConfig.SetDefaultForAllRoles(dev.Id);
                    return StepOutcome.Done(dev.Name);
                }

                // HDMI výstup TV se objevuje se zpožděním po zapnutí obrazu na TV: chvíli počkat.
                if (DateTime.UtcNow >= deadline)
                {
                    return StepOutcome.Fail(target == AudioTarget.Tv
                        ? "Zvukový výstup TV se neobjevil. Je TV zapnutá a přiřazená v Nastavení?"
                        : "Sluchátka nejsou připojená nebo přiřazená v Nastavení.");
                }
                await Task.Delay(500, ct);
            }
        }, ct);

    public VolumeState GetVolume()
    {
        lock (_gate)
        {
            try
            {
                var v = _volumeDevice?.AudioEndpointVolume;
                if (v is null) return new VolumeState(0, true);
                return new VolumeState((int)Math.Round(v.MasterVolumeLevelScalar * 100), v.Mute);
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Čtení hlasitosti selhalo");
                return new VolumeState(0, true);
            }
        }
    }

    public void SetVolume(int? level, bool? muted)
    {
        lock (_gate)
        {
            var v = _volumeDevice?.AudioEndpointVolume;
            if (v is null) return;
            if (level is { } l) v.MasterVolumeLevelScalar = Math.Clamp(l, 0, 100) / 100f;
            if (muted is { } m) v.Mute = m;
            else if (level is > 0 && v.Mute) v.Mute = false;
        }
    }

    private sealed record Dev(string Id, string Name);

    private List<Dev> ActiveDevices()
    {
        var list = new List<Dev>();
        foreach (var d in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            using (d) list.Add(new Dev(d.ID, d.FriendlyName));
        }
        return list;
    }

    private string? DefaultId()
    {
        if (!_enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)) return null;
        using var d = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        return d.ID;
    }

    private (Dev? Headphones, Dev? Tv) ResolveRoles(List<Dev> devices)
    {
        var a = _settings.Current.Devices;
        Dev? Find(string? id) => id is null ? null : devices.FirstOrDefault(d => d.Id == id);

        var tv = Find(a.TvAudioId)
            ?? (a.TvAudioId is null ? devices.FirstOrDefault(LooksLikeTv) : null);
        var hp = Find(a.HeadphonesAudioId)
            ?? (a.HeadphonesAudioId is null
                ? devices.FirstOrDefault(d => d != tv && LooksLikeHeadphones(d)) ?? devices.FirstOrDefault(d => d != tv && !LooksLikeHdmi(d))
                : null);
        return (hp, tv);
    }

    private static bool LooksLikeTv(Dev d) =>
        d.Name.Contains("SAMSUNG", StringComparison.OrdinalIgnoreCase)
        || d.Name.Contains(" TV", StringComparison.Ordinal);

    private static bool LooksLikeHdmi(Dev d) =>
        d.Name.Contains("NVIDIA High Definition", StringComparison.OrdinalIgnoreCase)
        || d.Name.Contains("HDMI", StringComparison.OrdinalIgnoreCase)
        || d.Name.Contains("DisplayPort", StringComparison.OrdinalIgnoreCase)
        || LooksLikeTv(d);

    private static bool LooksLikeHeadphones(Dev d) =>
        d.Name.Contains("Sluchátka", StringComparison.OrdinalIgnoreCase)
        || d.Name.Contains("Headphone", StringComparison.OrdinalIgnoreCase)
        || d.Name.Contains("Headset", StringComparison.OrdinalIgnoreCase);

    /// <summary>Hlasitost se sleduje na aktuálním výchozím výstupu: po jeho změně se callback přepojí.</summary>
    private void BindVolume()
    {
        lock (_gate)
        {
            try
            {
                if (_volumeDevice is not null)
                {
                    _volumeDevice.AudioEndpointVolume.OnVolumeNotification -= OnVolume;
                    _volumeDevice.Dispose();
                    _volumeDevice = null;
                }
                if (_enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
                {
                    _volumeDevice = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                    _volumeDevice.AudioEndpointVolume.OnVolumeNotification += OnVolume;
                }
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Napojení na hlasitost selhalo");
            }
        }
        VolumeChanged?.Invoke();
    }

    private void OnVolume(AudioVolumeNotificationData data) => VolumeChanged?.Invoke();

    private void ScheduleRebind()
    {
        // Callbacky IMMNotificationClient nesmí volat zpět do Core Audio synchronně.
        if (Interlocked.Exchange(ref _rebindPending, 1) == 1) return;
        Task.Run(async () =>
        {
            await Task.Delay(100);
            Interlocked.Exchange(ref _rebindPending, 0);
            BindVolume();
            DevicesChanged?.Invoke();
        });
    }

    void IMMNotificationClient.OnDeviceStateChanged(string deviceId, DeviceState newState) => ScheduleRebind();
    void IMMNotificationClient.OnDeviceAdded(string pwstrDeviceId) => ScheduleRebind();
    void IMMNotificationClient.OnDeviceRemoved(string deviceId) => ScheduleRebind();

    void IMMNotificationClient.OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render && role == Role.Multimedia) ScheduleRebind();
    }

    void IMMNotificationClient.OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    public void Dispose()
    {
        try { _enumerator.UnregisterEndpointNotificationCallback(this); } catch { /* při ukončení */ }
        lock (_gate)
        {
            if (_volumeDevice is not null)
            {
                _volumeDevice.AudioEndpointVolume.OnVolumeNotification -= OnVolume;
                _volumeDevice.Dispose();
            }
        }
        _enumerator.Dispose();
    }
}
