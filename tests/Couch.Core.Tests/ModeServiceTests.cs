using Couch.Core.Modes;
using Couch.Core.Services;
using Couch.Core.Settings;

namespace Couch.Core.Tests;

public class ModeServiceTests
{
    private readonly CallLog _log = new();
    private readonly FakeDisplay _display;
    private readonly FakeAudio _audio;
    private readonly FakeSteam _steam;
    private readonly InMemorySettingsStore _settings = new();
    private readonly ModeService _modes;

    public ModeServiceTests()
    {
        _display = new FakeDisplay(_log);
        _audio = new FakeAudio(_log);
        _steam = new FakeSteam(_log);
        _modes = new ModeService(_settings, _display, _audio, _steam);
    }

    [Fact]
    public async Task Activation_runs_display_then_audio_then_steam()
    {
        await _modes.ActivateAsync(ModeId.Couch, "test");

        Assert.Equal(["display:Tv", "audio:Headphones", "steam:BigPicture"], _log.Calls);
    }

    [Fact]
    public async Task Activation_uses_mode_config_and_remembers_active_mode()
    {
        _modes.UpdateConfig(ModeId.Desk, new ModeConfig { Display = DisplayTarget.Both, Audio = AudioTarget.Tv, Steam = SteamAction.Keep });

        var r = await _modes.ActivateAsync(ModeId.Desk, "test");

        Assert.Equal(["display:Both", "audio:Tv", "steam:Keep"], _log.Calls);
        Assert.True(r.Ok);
        Assert.Equal(ModeId.Desk, _modes.ActiveMode);
        Assert.Equal(ModeId.Desk, _settings.Current.ActiveMode);
        Assert.Equal(StepStatus.Skipped, r.Steps[2].Status);
    }

    [Fact]
    public async Task Second_activation_is_idempotent()
    {
        await _modes.ActivateAsync(ModeId.Couch, "test");
        var r = await _modes.ActivateAsync(ModeId.Couch, "test");

        Assert.All(r.Steps, s => Assert.Equal(StepStatus.AlreadySet, s.Status));
        Assert.True(r.Ok);
    }

    [Fact]
    public async Task Failing_step_does_not_stop_the_others()
    {
        _display.Result = StepOutcome.Fail("TV is not connected");

        var r = await _modes.ActivateAsync(ModeId.Couch, "test");

        Assert.Equal(["display:Tv", "audio:Headphones", "steam:BigPicture"], _log.Calls);
        Assert.False(r.Ok);
        Assert.Equal(StepStatus.Failed, r.Steps[0].Status);
        Assert.Equal("TV is not connected", r.Steps[0].Message);
        Assert.Equal(StepStatus.Ok, r.Steps[1].Status);
        Assert.Equal(StepStatus.Ok, r.Steps[2].Status);
    }

    [Fact]
    public async Task Exception_in_step_becomes_failed_result()
    {
        _display.Throw = new InvalidOperationException("boom");

        var r = await _modes.ActivateAsync(ModeId.Desk, "test");

        Assert.Equal(StepStatus.Failed, r.Steps[0].Status);
        Assert.Equal("boom", r.Steps[0].Message);
        Assert.Equal(3, _log.Calls.Count);
        Assert.Same(r, _modes.LastResult);
    }

    [Fact]
    public async Task Concurrent_activations_run_one_after_another()
    {
        await Task.WhenAll(_modes.ActivateAsync(ModeId.Couch, "a"), _modes.ActivateAsync(ModeId.Desk, "b"));

        Assert.Equal(6, _log.Calls.Count);
        // Steps of one activation don't interleave with another.
        var first = _log.Calls[0].EndsWith("Tv") ? "Couch" : "Desk";
        if (first == "Couch")
            Assert.Equal(["display:Tv", "audio:Headphones", "steam:BigPicture", "display:Monitor", "audio:Headphones", "steam:Window"], _log.Calls);
        else
            Assert.Equal(["display:Monitor", "audio:Headphones", "steam:Window", "display:Tv", "audio:Headphones", "steam:BigPicture"], _log.Calls);
        Assert.False(_modes.IsActivating);
    }
}
