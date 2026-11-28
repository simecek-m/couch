using Couch.Core.Services;
using Couch.Core.Settings;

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

public sealed class FakeController : IControllerService
{
    public ControllerState Current { get; private set; } = ControllerState.Disconnected;
    public event Action<ControllerState, ControllerState>? StateChanged;

    public void Set(ControllerConnection c)
    {
        var prev = Current;
        Current = new ControllerState(c, c == ControllerConnection.None ? null : "DualSense");
        StateChanged?.Invoke(prev, Current);
    }
}
