using Couch.Devices;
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

public enum ControllerConnection { None, Bluetooth, Usb, Wireless }

/// <summary>The controller automation reacts to: the first wireless one, otherwise the first on a cable.</summary>
public sealed record ControllerState(ControllerConnection Connection, string? Name)
{
    public static readonly ControllerState Disconnected = new(ControllerConnection.None, null);

    public bool IsWireless => Connection is ControllerConnection.Bluetooth or ControllerConnection.Wireless;

    public static ControllerState From(IEnumerable<DetectedDevice> devices)
    {
        var controllers = devices.Where(d => d.Kind == DeviceKind.Controller).ToList();
        var pick = controllers.FirstOrDefault(d => d.Connection != DeviceConnection.Usb) ?? controllers.FirstOrDefault();
        return pick is null ? Disconnected : new ControllerState(pick.Connection switch
        {
            DeviceConnection.Bluetooth => ControllerConnection.Bluetooth,
            DeviceConnection.Wireless => ControllerConnection.Wireless,
            _ => ControllerConnection.Usb,
        }, pick.Name);
    }
}

/// <summary>A present device with its last battery reading (null = not read yet or the plugin can't read it).</summary>
public sealed record DeviceStatus(DetectedDevice Device, BatteryReading? Battery);

/// <summary>Devices recognized by the loaded plugins.</summary>
public interface IDeviceService
{
    /// <summary>Present devices after debounce.</summary>
    IReadOnlyList<DetectedDevice> Present { get; }

    /// <summary>Present devices with batteries.</summary>
    IReadOnlyList<DeviceStatus> Devices { get; }

    /// <summary>A settled change of the present devices (previous, new).</summary>
    event Action<IReadOnlyList<DetectedDevice>, IReadOnlyList<DetectedDevice>>? PresenceChanged;

    /// <summary>Anything in <see cref="Devices"/> changed (presence or a battery).</summary>
    event Action? Changed;
}

/// <summary>Present HID interfaces and a notification when one arrives or leaves.</summary>
public interface IHidSource
{
    IReadOnlyList<HidInterface> Enumerate();
    event Action? Changed;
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
