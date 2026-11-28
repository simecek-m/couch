using Couch.Core.Settings;

namespace Couch.Core.Services;

public enum StepStatus { Ok, AlreadySet, Skipped, Failed }

/// <summary>Result of one activation step (display, audio, Steam).</summary>
public sealed record StepOutcome(StepStatus Status, string? Message = null)
{
    public static StepOutcome Done(string? message = null) => new(StepStatus.Ok, message);
    public static StepOutcome Already(string? message = null) => new(StepStatus.AlreadySet, message);
    public static StepOutcome Skip(string? message = null) => new(StepStatus.Skipped, message);
    public static StepOutcome Fail(string message) => new(StepStatus.Failed, message);
}

public sealed record DisplayInfo(string Path, string Name, bool Active, bool IsMonitor, bool IsTv);

public interface IDisplayService
{
    IReadOnlyList<DisplayInfo> GetDisplays();
    Task<StepOutcome> ApplyAsync(DisplayTarget target, CancellationToken ct = default);
    event Action? Changed;
}

public sealed record AudioOutput(string Id, string Name, bool IsDefault, bool IsHeadphones, bool IsTv);

public sealed record VolumeState(int Level, bool Muted);

public interface IAudioService
{
    IReadOnlyList<AudioOutput> GetOutputs();
    Task<StepOutcome> SetDefaultOutputAsync(AudioTarget target, CancellationToken ct = default);
    VolumeState GetVolume();
    void SetVolume(int? level, bool? muted);
    event Action? VolumeChanged;
    event Action? DevicesChanged;
}

public sealed record SteamState(bool Running, bool BigPicture);

public interface ISteamService
{
    SteamState GetState();
    Task<StepOutcome> ApplyAsync(SteamAction action, CancellationToken ct = default);
    event Action? Changed;
}

public enum ControllerConnection { None, Bluetooth, Usb }

/// <param name="Path">Path of the controller's HID interface (for reading the battery).</param>
public sealed record ControllerState(ControllerConnection Connection, string? Name, string? Path = null)
{
    public static readonly ControllerState Disconnected = new(ControllerConnection.None, null);
}

public enum BatteryDeviceKind { Controller, Headset }

/// <summary>Battery of a wireless device. Percent is null when the device doesn't respond (off, out of range).</summary>
public sealed record DeviceBattery(BatteryDeviceKind Kind, string Name, int? Percent, bool Charging);

public interface IBatteryService
{
    IReadOnlyList<DeviceBattery> Current { get; }
    event Action? Changed;
}

public interface IControllerService
{
    /// <summary>State after debounce.</summary>
    ControllerState Current { get; }

    /// <summary>A settled state change (previous, new).</summary>
    event Action<ControllerState, ControllerState>? StateChanged;
}

public enum MouseButton { Left, Right }

public interface IInputService
{
    void Move(double dx, double dy);
    void Button(MouseButton button, bool down);
    void Scroll(double dy);
    void Text(string text);
    /// <summary>A combination such as "alt+tab", "win+d", "backspace".</summary>
    bool Key(string combo);
}
