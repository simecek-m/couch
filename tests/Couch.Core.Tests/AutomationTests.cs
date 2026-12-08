using Couch.Core.Automation;
using Couch.Core.Devices;
using Couch.Core.Modes;
using Couch.Core.Services;
using Couch.Core.Settings;
using Couch.Devices;
using Microsoft.Extensions.Time.Testing;

namespace Couch.Core.Tests;

public class AutomationTests
{
    private static readonly ControllerState Off = ControllerState.Disconnected;
    private static readonly ControllerState Bt = new(ControllerConnection.Bluetooth, "DualSense");
    private static readonly ControllerState Usb = new(ControllerConnection.Usb, "DualSense");

    private static ControllerSettings Cfg(ModeChoice on = ModeChoice.Couch, ModeChoice off = ModeChoice.Desk, ConnectionFilter f = ConnectionFilter.BluetoothOnly) =>
        new() { OnConnect = on, OnDisconnect = off, Connection = f };

    [Fact]
    public void Bluetooth_connect_and_disconnect_map_to_modes()
    {
        Assert.Equal(ModeId.Couch, AutomationService.Decide(Off, Bt, Cfg()));
        Assert.Equal(ModeId.Desk, AutomationService.Decide(Bt, Off, Cfg()));
    }

    [Fact]
    public void Cable_is_ignored_with_bluetooth_only_filter()
    {
        Assert.Null(AutomationService.Decide(Off, Usb, Cfg()));
        Assert.Null(AutomationService.Decide(Usb, Off, Cfg()));
    }

    [Fact]
    public void Cable_counts_with_any_filter()
    {
        Assert.Equal(ModeId.Couch, AutomationService.Decide(Off, Usb, Cfg(f: ConnectionFilter.Any)));
        Assert.Equal(ModeId.Desk, AutomationService.Decide(Usb, Off, Cfg(f: ConnectionFilter.Any)));
    }

    [Fact]
    public void None_choice_does_nothing()
    {
        Assert.Null(AutomationService.Decide(Off, Bt, Cfg(on: ModeChoice.None)));
        Assert.Null(AutomationService.Decide(Bt, Off, Cfg(off: ModeChoice.None)));
    }

    [Fact]
    public void Disabled_automation_does_nothing()
    {
        var cfg = Cfg(f: ConnectionFilter.Any);
        cfg.Enabled = false;
        Assert.Null(AutomationService.Decide(Off, Bt, cfg));
        Assert.Null(AutomationService.Decide(Bt, Off, cfg));
        Assert.Null(AutomationService.Decide(Off, Usb, cfg));
    }

    [Fact]
    public void Automation_is_enabled_by_default_and_in_old_settings()
    {
        Assert.True(new ControllerSettings().Enabled);
        var old = System.Text.Json.JsonSerializer.Deserialize<CouchSettings>(
            """{ "controller": { "onConnect": "couch", "onDisconnect": "desk", "connection": "any" } }""", CouchJson.Options)!;
        Assert.True(old.Controller.Enabled);
    }

    [Fact]
    public void Old_settings_have_no_plugins_enabled()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<CouchSettings>("""{ "language": "cs" }""", CouchJson.Options)!;
        old.Normalize();
        Assert.Empty(old.Plugins.Enabled);
    }

    [Fact]
    public void Vendor_dongle_counts_as_wireless()
    {
        var dongle = new ControllerState(ControllerConnection.Wireless, "Pad");
        Assert.Equal(ModeId.Couch, AutomationService.Decide(Off, dongle, Cfg()));
        Assert.Equal(ModeId.Desk, AutomationService.Decide(dongle, Off, Cfg()));
    }

    [Fact]
    public void Wireless_controller_wins_over_cable_when_several_are_present()
    {
        DetectedDevice Pad(string key, DeviceConnection c) => new(key, key, DeviceKind.Controller, c, []) { PluginId = "p" };
        var headset = new DetectedDevice("h", "Headset", DeviceKind.Headset, DeviceConnection.Wireless, []) { PluginId = "p" };
        Assert.Equal(new ControllerState(ControllerConnection.Bluetooth, "b"),
            ControllerState.From([headset, Pad("a", DeviceConnection.Usb), Pad("b", DeviceConnection.Bluetooth)]));
        Assert.Equal(ControllerState.Disconnected, ControllerState.From([headset]));
    }

    [Fact]
    public void Switching_between_cable_and_bluetooth_does_nothing()
    {
        Assert.Null(AutomationService.Decide(Bt, Usb, Cfg(f: ConnectionFilter.Any)));
        Assert.Null(AutomationService.Decide(Usb, Bt, Cfg(f: ConnectionFilter.Any)));
    }

    [Fact]
    public async Task Controller_events_activate_modes_but_not_already_active_one()
    {
        var log = new CallLog();
        var settings = new InMemorySettingsStore();
        var modes = new ModeService(settings, new FakeDisplay(log), new FakeAudio(log), new FakeSteam(log));
        var controller = new FakeDevices();
        using var auto = new AutomationService(controller, modes, settings);

        controller.Set(ControllerConnection.Bluetooth);
        await auto.LastActivation!;
        Assert.Equal(ModeId.Couch, modes.ActiveMode);

        // Reconnecting while Couch mode is already active doesn't run the mode again.
        var calls = log.Calls.Count;
        controller.Set(ControllerConnection.None);
        await auto.LastActivation!;
        Assert.Equal(ModeId.Desk, modes.ActiveMode);
        var afterDesk = log.Calls.Count;
        Assert.True(afterDesk > calls);

        settings.Update(s => s.Controller.OnConnect = ModeChoice.Desk);
        var last = auto.LastActivation;
        controller.Set(ControllerConnection.Bluetooth);
        Assert.Same(last, auto.LastActivation);
        Assert.Equal(afterDesk, log.Calls.Count);
    }
}

public class AutomationRetryTests
{
    [Fact]
    public async Task Incomplete_activation_is_retried_on_next_controller_event()
    {
        var log = new CallLog();
        var settings = new InMemorySettingsStore();
        var display = new FakeDisplay(log) { Result = StepOutcome.Fail("TV is not connected") };
        var modes = new ModeService(settings, display, new FakeAudio(log), new FakeSteam(log));
        var controller = new FakeDevices();
        using var auto = new AutomationService(controller, modes, settings);
        settings.Update(s => s.Controller.OnDisconnect = ModeChoice.None);

        controller.Set(ControllerConnection.Bluetooth);
        await auto.LastActivation!;
        Assert.False(modes.LastResult!.Ok);
        var first = auto.LastActivation;

        controller.Set(ControllerConnection.None);
        display.Result = null;
        controller.Set(ControllerConnection.Bluetooth);
        Assert.NotSame(first, auto.LastActivation);
        await auto.LastActivation!;
        Assert.True(modes.LastResult!.Ok);
    }
}

public class StableStateTrackerTests
{
    private static readonly ControllerState Off = ControllerState.Disconnected;
    private static readonly ControllerState Bt = new(ControllerConnection.Bluetooth, "DualSense");

    [Fact]
    public void Change_is_reported_only_after_state_is_stable_for_two_seconds()
    {
        var time = new FakeTimeProvider();
        using var t = new StableStateTracker<ControllerState>(Off, time);
        var events = new List<(ControllerState, ControllerState)>();
        t.StableChanged += (a, b) => events.Add((a, b));

        t.Observe(Bt);
        time.Advance(TimeSpan.FromMilliseconds(1999));
        Assert.Empty(events);
        time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal([(Off, Bt)], events);
        Assert.Equal(Bt, t.Stable);
    }

    [Fact]
    public void Bluetooth_flapping_during_power_on_reports_a_single_connect()
    {
        var time = new FakeTimeProvider();
        using var t = new StableStateTracker<ControllerState>(Off, time);
        var events = new List<(ControllerState, ControllerState)>();
        t.StableChanged += (a, b) => events.Add((a, b));

        foreach (var s in new[] { Bt, Off, Bt, Off, Bt })
        {
            t.Observe(s);
            time.Advance(TimeSpan.FromMilliseconds(400));
        }
        time.Advance(TimeSpan.FromSeconds(3));

        Assert.Equal([(Off, Bt)], events);
    }

    [Fact]
    public void Flapping_that_ends_in_original_state_reports_nothing()
    {
        var time = new FakeTimeProvider();
        using var t = new StableStateTracker<ControllerState>(Off, time);
        var count = 0;
        t.StableChanged += (_, _) => count++;

        t.Observe(Bt);
        time.Advance(TimeSpan.FromMilliseconds(500));
        t.Observe(Off);
        time.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(0, count);
    }
}
