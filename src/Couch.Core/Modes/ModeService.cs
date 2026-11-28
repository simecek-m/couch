using Couch.Core.Services;
using Couch.Core.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Couch.Core.Modes;

public sealed record StepResult(string Step, StepStatus Status, string? Message);

public sealed record ActivationResult(ModeId Mode, string Source, DateTimeOffset At, IReadOnlyList<StepResult> Steps)
{
    public bool Ok => Steps.All(s => s.Status != StepStatus.Failed);
}

/// <summary>
/// Combines display, audio and Steam into modes. Activation always runs in the order display → audio → Steam,
/// every step is idempotent and a failure of one step does not stop the others.
/// </summary>
public sealed class ModeService
{
    public const string StepDisplay = "display";
    public const string StepAudio = "audio";
    public const string StepSteam = "steam";

    private readonly ISettingsStore _settings;
    private readonly IDisplayService _display;
    private readonly IAudioService _audio;
    private readonly ISteamService _steam;
    private readonly TimeProvider _time;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private volatile bool _activating;
    private ModeId? _activatingMode;
    private ActivationResult? _last;

    public ModeService(ISettingsStore settings, IDisplayService display, IAudioService audio, ISteamService steam,
        TimeProvider? time = null, ILogger<ModeService>? log = null)
    {
        _settings = settings;
        _display = display;
        _audio = audio;
        _steam = steam;
        _time = time ?? TimeProvider.System;
        _log = (ILogger?)log ?? NullLogger.Instance;
    }

    public event Action? Changed;

    public ModeId? ActiveMode => _settings.Current.ActiveMode;
    public bool IsActivating => _activating;
    public ModeId? ActivatingMode => _activatingMode;
    public ActivationResult? LastResult => _last;

    public ModeConfig GetConfig(ModeId id) => _settings.Current.GetMode(id);

    public void UpdateConfig(ModeId id, ModeConfig config)
    {
        _settings.Update(s => s.Modes[id] = new ModeConfig { Display = config.Display, Audio = config.Audio, Steam = config.Steam });
        Changed?.Invoke();
    }

    public async Task<ActivationResult> ActivateAsync(ModeId id, string source, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _activating = true;
            _activatingMode = id;
            Changed?.Invoke();

            var cfg = GetConfig(id);
            _log.LogInformation("Activating mode {Mode} ({Source}): display {Display}, audio {Audio}, Steam {Steam}",
                id, source, cfg.Display, cfg.Audio, cfg.Steam);

            var steps = new List<StepResult>(3)
            {
                // Audio after display: the TV's HDMI output appears only once the TV is on as a display.
                await RunStep(StepDisplay, () => _display.ApplyAsync(cfg.Display, ct)).ConfigureAwait(false),
                await RunStep(StepAudio, () => _audio.SetDefaultOutputAsync(cfg.Audio, ct)).ConfigureAwait(false),
                await RunStep(StepSteam, () => _steam.ApplyAsync(cfg.Steam, ct)).ConfigureAwait(false),
            };

            var result = new ActivationResult(id, source, _time.GetUtcNow(), steps);
            _last = result;
            _settings.Update(s => s.ActiveMode = id);
            return result;
        }
        finally
        {
            _activating = false;
            _activatingMode = null;
            _gate.Release();
            Changed?.Invoke();
        }
    }

    private async Task<StepResult> RunStep(string name, Func<Task<StepOutcome>> step)
    {
        StepOutcome outcome;
        try
        {
            outcome = await step().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            outcome = StepOutcome.Fail(ex.Message);
        }

        if (outcome.Status == StepStatus.Failed)
            _log.LogWarning("Step {Step} failed: {Message}", name, outcome.Message);
        else
            _log.LogInformation("Step {Step}: {Status} {Message}", name, outcome.Status, outcome.Message);

        return new StepResult(name, outcome.Status, outcome.Message);
    }
}
