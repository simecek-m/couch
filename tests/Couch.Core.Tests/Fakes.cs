using Couch.Core.Services;
using Couch.Core.Settings;
using Couch.Devices;

namespace Couch.Core.Tests;

/// <summary>Records the order of step calls across services.</summary>
public sealed class CallLog
{
    public List<string> Calls { get; } = [];
    public void Add(string s) { lock (Calls) Calls.Add(s); }
}

public sealed class FakeDisplay(CallLog log) : IDisplayService
{
    public DisplayTarget? Current { get; set; }
    public Exception? Throw { get; set; }
    public StepOutcome? Result { get; set; }

    public IReadOnlyList<DisplayInfo> GetDisplays() => [];
    public event Action? Changed { add { } remove { } }

    public Task<StepOutcome> ApplyAsync(DisplayTarget target, CancellationToken ct = default)
    {
        log.Add("display:" + target);
        if (Throw is not null) throw Throw;
        if (Result is not null) return Task.FromResult(Result);
        if (Current == target) return Task.FromResult(StepOutcome.Already());
        Current = target;
        return Task.FromResult(StepOutcome.Done());
    }
}

public sealed class FakeAudio(CallLog log) : IAudioService
{
    public AudioTarget? Current { get; set; }
    public StepOutcome? Result { get; set; }

    public IReadOnlyList<AudioOutput> GetOutputs() => [];
    public VolumeState GetVolume() => new(50, false);
    public void SetVolume(int? level, bool? muted) { }
    public event Action? VolumeChanged { add { } remove { } }
    public event Action? DevicesChanged { add { } remove { } }

    public Task<StepOutcome> SetDefaultOutputAsync(AudioTarget target, CancellationToken ct = default)
    {
        log.Add("audio:" + target);
        if (Result is not null) return Task.FromResult(Result);
        if (Current == target) return Task.FromResult(StepOutcome.Already());
        Current = target;
        return Task.FromResult(StepOutcome.Done());
    }
}

public sealed class FakeSteam(CallLog log) : ISteamService
{
    public SteamAction? Current { get; set; }

    public SteamState GetState() => new(Current is not null, Current == SteamAction.BigPicture);
    public event Action? Changed { add { } remove { } }

    public Task<StepOutcome> ApplyAsync(SteamAction action, CancellationToken ct = default)
    {
        log.Add("steam:" + action);
        if (action == SteamAction.Keep) return Task.FromResult(StepOutcome.Skip());
        if (action == SteamAction.Close)
        {
            if (Current is null) return Task.FromResult(StepOutcome.Already());
            Current = null;
            return Task.FromResult(StepOutcome.Done());
        }
        if (Current == action) return Task.FromResult(StepOutcome.Already());
        Current = action;
        return Task.FromResult(StepOutcome.Done());
    }
}

/// <summary>Device service driven by hand: <see cref="Set"/> settles the given controller connection at once.</summary>
public sealed class FakeDevices : IDeviceService
{
    public IReadOnlyList<DetectedDevice> Present { get; private set; } = [];
    public IReadOnlyList<DeviceStatus> Devices => Present.Select(d => new DeviceStatus(d, null)).ToList();
    public event Action<IReadOnlyList<DetectedDevice>, IReadOnlyList<DetectedDevice>>? PresenceChanged;
    public event Action? Changed;

    public void Set(ControllerConnection c)
    {
        var prev = Present;
        Present = c switch
        {
            ControllerConnection.None => [],
            _ => [new DetectedDevice("controller", "DualSense", DeviceKind.Controller,
                c == ControllerConnection.Usb ? DeviceConnection.Usb : c == ControllerConnection.Wireless ? DeviceConnection.Wireless : DeviceConnection.Bluetooth, ["path"]) { PluginId = "dualsense" }],
        };
        PresenceChanged?.Invoke(prev, Present);
        Changed?.Invoke();
    }
}

/// <summary>HID interfaces set by hand.</summary>
public sealed class FakeHid : IHidSource
{
    public List<HidInterface> Interfaces { get; } = [];
    public event Action? Changed;

    public IReadOnlyList<HidInterface> Enumerate() => Interfaces.ToList();

    public void Set(params string[] paths)
    {
        Interfaces.Clear();
        Interfaces.AddRange(paths.Select(HidInterface.Parse));
        Changed?.Invoke();
    }
}
