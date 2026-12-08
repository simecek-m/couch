using Couch.Core.Settings;
using Couch.Core.Windows;
using Couch.Devices;
using Couch.Plugins.DualSense;
using Couch.Plugins.HyperX;

namespace Couch.Core.Tests;

public class SettingsStoreTests
{
    [Fact]
    public void Settings_survive_reload_and_write_is_atomic()
    {
        var dir = Path.Combine(Path.GetTempPath(), "couch-test-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        try
        {
            var a = new SettingsStore(path);
            a.Update(s =>
            {
                s.ActiveMode = ModeId.Desk;
                s.Modes[ModeId.Couch].Steam = SteamAction.Keep;
                s.Controller.Connection = ConnectionFilter.Any;
            });

            Assert.False(File.Exists(path + ".tmp"));
            var json = File.ReadAllText(path);
            Assert.Contains("\"activeMode\": \"desk\"", json);
            Assert.Contains("\"schemaVersion\": 1", json);

            var b = new SettingsStore(path).Current;
            Assert.Equal(ModeId.Desk, b.ActiveMode);
            Assert.Equal(SteamAction.Keep, b.Modes[ModeId.Couch].Steam);
            Assert.Equal(ConnectionFilter.Any, b.Controller.Connection);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Appearance_survives_reload_and_unknown_values_fall_back()
    {
        var dir = Path.Combine(Path.GetTempPath(), "couch-test-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        try
        {
            var fresh = new SettingsStore(path).Current;
            Assert.Equal(ThemeMode.Dark, fresh.Appearance.Mode);
            Assert.Equal(ThemeColor.Pink, fresh.Appearance.Color);

            new SettingsStore(path).Update(s => s.Appearance = new AppearanceSettings { Mode = ThemeMode.System, Color = ThemeColor.Teal });
            Assert.Contains("\"color\": \"teal\"", File.ReadAllText(path));
            var b = new SettingsStore(path).Current;
            Assert.Equal(ThemeMode.System, b.Appearance.Mode);
            Assert.Equal(ThemeColor.Teal, b.Appearance.Color);

            var odd = new CouchSettings { Appearance = new AppearanceSettings { Mode = (ThemeMode)42, Color = (ThemeColor)42 } };
            odd.Normalize();
            Assert.Equal(ThemeMode.Dark, odd.Appearance.Mode);
            Assert.Equal(ThemeColor.Pink, odd.Appearance.Color);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Broken_file_falls_back_to_defaults_and_is_kept_aside()
    {
        var dir = Path.Combine(Path.GetTempPath(), "couch-test-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(path, "{ nope");
            var s = new SettingsStore(path).Current;

            Assert.Equal(DisplayTarget.Tv, s.Modes[ModeId.Couch].Display);
            Assert.True(File.Exists(path + ".broken"));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Missing_parts_are_filled_with_defaults()
    {
        var s = System.Text.Json.JsonSerializer.Deserialize<CouchSettings>("{\"modes\":{\"desk\":{\"display\":\"both\",\"audio\":\"tv\",\"steam\":\"keep\"}},\"server\":{\"port\":5}}", CouchJson.Options)!;
        s.Normalize();

        Assert.Equal(DisplayTarget.Both, s.Modes[ModeId.Desk].Display);
        Assert.Equal(SteamAction.BigPicture, s.Modes[ModeId.Couch].Steam);
        Assert.Equal(47900, s.Server.Port);
    }

    [Fact]
    public void Steam_close_round_trips_as_close()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new ModeConfig { Steam = SteamAction.Close }, CouchJson.Options);
        Assert.Contains("\"steam\": \"close\"", json);
        var back = System.Text.Json.JsonSerializer.Deserialize<ModeConfig>(json, CouchJson.Options)!;
        Assert.Equal(SteamAction.Close, back.Steam);
    }
}

public class DualSenseDetectTests
{
    [Theory]
    [InlineData(@"\\?\HID#VID_054C&PID_0CE6&MI_03#8&1a2b&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", true, false, false)]
    [InlineData(@"\\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&0002054c_PID&0ce6#9&2c3d&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", true, false, true)]
    [InlineData(@"\\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&0002054c_PID&0df2#9&2c3d&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", true, true, true)]
    [InlineData(@"\\?\HID#VID_054C&PID_09CC#8&1&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", false, false, false)]
    [InlineData(@"\\?\HID#VID_046D&PID_C52B&MI_00#8&1&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", false, false, false)]
    public void Recognizes_dualsense_and_connection_type(string path, bool match, bool edge, bool bluetooth)
    {
        var found = new DualSensePlugin().Detect([HidInterface.Parse(path)]).ToList();
        Assert.Equal(match, found.Count == 1);
        if (!match) return;
        Assert.Equal(edge ? "DualSense Edge" : "DualSense", found[0].Name);
        Assert.Equal(bluetooth ? DeviceConnection.Bluetooth : DeviceConnection.Usb, found[0].Connection);
    }
}

public class SteamTitleTests
{
    [Theory]
    [InlineData("Steam Big Picture Mode", true)]
    [InlineData("Steam – režim Big Picture", true)]
    [InlineData("Steam", false)]
    [InlineData("Big Picture notes.txt - Notepad", false)]
    public void Recognizes_big_picture_window_in_any_language(string title, bool expected) =>
        Assert.Equal(expected, SteamService.IsBigPictureTitle(title));
}

public class BatteryParsingTests
{
    private static byte[] Pad(int length, params byte[] start)
    {
        var b = new byte[length];
        start.CopyTo(b, 0);
        return b;
    }

    [Fact]
    public void HyperX_reply_captured_on_real_dongle_is_28_percent()
    {
        var reply = Pad(64, 0x0C, 0x02, 0x03, 0x01, 0x00, 0x06, 0x1C, 0x0E, 0xB1);
        Assert.Equal(28, HyperXCloudPlugin.Parse(reply, 0x06));
    }

    [Fact]
    public void HyperX_ignores_other_reports_and_headset_off()
    {
        Assert.Null(HyperXCloudPlugin.Parse(Pad(64, 0x0D, 0x02, 0x03, 0x01, 0x00, 0x06, 0x1C), 0x06));
        Assert.Null(HyperXCloudPlugin.Parse(Pad(64, 0x0C, 0x02, 0x03, 0x01, 0x00, 0x48, 0x01), 0x06));
        Assert.Null(HyperXCloudPlugin.Parse(Pad(64, 0x0C, 0x02, 0x03, 0x01, 0x00, 0x06, 0xFF), 0x06));
        Assert.Equal(0, HyperXCloudPlugin.Parse(Pad(64, 0x0C, 0x02, 0x03, 0x01, 0x00, 0x48, 0x00), 0x48));
    }

    [Theory]
    [InlineData(@"\\?\HID#VID_03F0&PID_02CC&MI_03&Col05#d&98fa969&0&0004#{4d1e55b2-f16f-11cf-88cb-001111000030}", true)]
    [InlineData(@"\\?\HID#VID_03F0&PID_06BE&MI_03&Col05#x#{4d1e55b2-f16f-11cf-88cb-001111000030}", true)]
    [InlineData(@"\\?\HID#VID_03F0&PID_02CC&MI_00#x#{4d1e55b2-f16f-11cf-88cb-001111000030}", false)]
    public void Finds_hyperx_dongle_interface(string path, bool expected) =>
        Assert.Equal(expected, HyperXCloudPlugin.IsDongleControl(HidInterface.Parse(path)));

    [Fact]
    public void DualSense_usb_report_battery_and_charging()
    {
        var r = new byte[64];
        r[0] = 0x01;
        r[53] = 0x17; // charging, level 7
        Assert.Equal(new BatteryReading(75, true), DualSensePlugin.Parse(r, 64));
        r[53] = 0x03; // discharging, level 3
        Assert.Equal(new BatteryReading(35, false), DualSensePlugin.Parse(r, 64));
        r[53] = 0x2A; // full
        Assert.Equal(new BatteryReading(100, false), DualSensePlugin.Parse(r, 64));
        r[53] = 0xA0; // error
        Assert.Null(DualSensePlugin.Parse(r, 64));
    }

    [Fact]
    public void DualSense_bluetooth_full_report_uses_offset_54_and_short_report_is_ignored()
    {
        var r = new byte[78];
        r[0] = 0x31;
        r[54] = 0x0A;
        Assert.Equal(new BatteryReading(100, false), DualSensePlugin.Parse(r, 78));
        var simple = new byte[78];
        simple[0] = 0x01;
        Assert.Null(DualSensePlugin.Parse(simple, 10));
    }
}

public class InputTests
{
    [Fact]
    public void Slow_moves_are_not_amplified_more_than_fast_ones()
    {
        var (slow, _) = InputService.Accelerate(1, 0);
        var (fast, _) = InputService.Accelerate(30, 0);
        Assert.True(fast / 30 > slow / 1);
    }

    [Theory]
    [InlineData("alt+tab")]
    [InlineData("win+d")]
    [InlineData("ctrl+v")]
    [InlineData("alt+f4")]
    [InlineData("f11")]
    [InlineData("space")]
    [InlineData("backspace")]
    [InlineData("esc")]
    public void Known_shortcuts_map_to_keys(string combo)
    {
        Assert.All(combo.Split('+'), k => Assert.True(InputService.Keys.ContainsKey(k), k));
    }
}
