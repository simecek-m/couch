using Couch.Core.Devices;
using Couch.Core.Settings;
using Couch.Devices;
using Couch.Plugins.DualSense;
using Couch.Plugins.HyperX;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Couch.Core.Tests;

public class HidInterfaceTests
{
    [Theory]
    [InlineData(@"\\?\HID#VID_054C&PID_0CE6&MI_03#8&1a2b&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", 0x054C, 0x0CE6, 3, false)]
    [InlineData(@"\\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&0002054c_PID&0ce6#9&2c3d&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", 0x054C, 0x0CE6, null, true)]
    [InlineData(@"\\?\HID#VID_03F0&PID_02CC&MI_03&Col05#d&98fa969&0&0004#{4d1e55b2-f16f-11cf-88cb-001111000030}", 0x03F0, 0x02CC, 3, false)]
    public void Parses_ids_from_usb_and_bluetooth_paths(string path, int vid, int pid, int? mi, bool bluetooth)
    {
        var hid = HidInterface.Parse(path);
        Assert.Equal(vid, hid.VendorId);
        Assert.Equal(pid, hid.ProductId);
        Assert.Equal(mi, hid.Interface);
        Assert.Equal(bluetooth, hid.Bluetooth);
    }
}

public class PluginTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "couch-plugins-" + Guid.NewGuid().ToString("N"));
    private string User => Path.Combine(_root, "user");
    private static readonly System.Reflection.Assembly[] BuiltIn = [typeof(DualSensePlugin).Assembly, typeof(HyperXCloudPlugin).Assembly];

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Puts the built DualSense plugin into the user's plugin folder, as a community plugin.</summary>
    private string AddCommunity(string folder = "MyPad", string id = "dualsense", string version = "1.0.0")
    {
        var dir = Path.Combine(User, folder);
        Directory.CreateDirectory(dir);
        File.Copy(typeof(DualSensePlugin).Assembly.Location, Path.Combine(dir, "Couch.Plugins.DualSense.dll"), true);
        File.WriteAllText(Path.Combine(dir, "plugin.json"),
            $$"""{ "id": "{{id}}", "name": "My pad", "version": "{{version}}", "kinds": ["controller"], "assembly": "Couch.Plugins.DualSense.dll" }""");
        return dir;
    }

    [Fact]
    public void Built_in_plugins_embed_a_valid_manifest_with_kinds()
    {
        var kinds = BuiltIn.Select(a => PluginManifest.Read(a)).Select(r => Assert.IsType<PluginManifest>(r.Manifest).Kinds![0]);
        Assert.Equal([DeviceKind.Controller, DeviceKind.Headset], kinds);
    }

    [Theory]
    [InlineData("""{ "id": "Bad Id", "name": "X", "assembly": "x.dll" }""")]
    [InlineData("""{ "id": "x", "name": "X", "assembly": "..\evil.dll" }""")]
    [InlineData("""{ "id": "x", "name": "", "assembly": "x.dll" }""")]
    [InlineData("""{ "id": "x", "name": "X", "kinds": ["toaster"], "assembly": "x.dll" }""")]
    [InlineData("""not json""")]
    public void Invalid_manifest_is_rejected(string json)
    {
        Directory.CreateDirectory(User);
        File.WriteAllText(Path.Combine(User, "plugin.json"), json);
        var (m, error) = PluginManifest.Read(User);
        Assert.Null(m);
        Assert.NotNull(error);
    }

    [Fact]
    public void Built_in_plugins_run_by_default_and_can_be_turned_off()
    {
        var settings = new InMemorySettingsStore();
        using var manager = new PluginManager(User, BuiltIn, settings);
        Assert.Equal(["dualsense", "hyperx"], manager.Active.Select(p => p.Id));
        Assert.All(manager.Plugins, p => Assert.True(p.BuiltIn && p.Enabled && p.Loaded && p.Folder is null));

        settings.Update(s => s.Plugins.Disabled = ["hyperx"]);
        Assert.Equal(["dualsense"], manager.Active.Select(p => p.Id));
        Assert.False(manager.Plugins.Single(p => p.Id == "hyperx").Enabled);
        // Enabled lists community plugins only; it can't turn a disabled built-in back on.
        settings.Update(s => s.Plugins.Enabled = ["hyperx"]);
        Assert.Equal(["dualsense"], manager.Active.Select(p => p.Id));
    }

    [Fact]
    public void Community_plugin_loads_only_once_enabled_and_unloads_when_disabled()
    {
        AddCommunity();
        var settings = new InMemorySettingsStore();
        using var manager = new PluginManager(User, [], settings);
        var active = new List<int>();
        manager.ActiveChanged += a => active.Add(a.Count);

        var info = Assert.Single(manager.Plugins);
        Assert.Equal(("dualsense", false, false, false), (info.Id, info.BuiltIn, info.Enabled, info.Loaded));
        Assert.Empty(manager.Active);

        settings.Update(s => s.Plugins.Enabled = ["dualsense"]);
        var plugin = Assert.Single(manager.Active);
        // Its own load context, yet the SDK types are Couch's.
        Assert.NotSame(typeof(DualSensePlugin), plugin.GetType());
        Assert.IsAssignableFrom<IBatteryCapability>(plugin);
        Assert.True(manager.Plugins[0].Loaded);

        settings.Update(s => s.Plugins.Enabled = []);
        Assert.Empty(manager.Active);
        Assert.Equal([1, 0], active);
    }

    [Fact]
    public void Community_plugin_cannot_take_a_built_in_id_and_rescan_picks_up_new_ones()
    {
        var settings = new InMemorySettingsStore();
        using var manager = new PluginManager(User, BuiltIn, settings);
        Assert.Equal(2, manager.Plugins.Count);

        AddCommunity(folder: "Copy", id: "dualsense");
        manager.Rescan();
        var copy = manager.Plugins.Single(p => p.Folder?.EndsWith("Copy") == true);
        Assert.Contains("already used", copy.Error);
        Assert.Equal(["dualsense", "hyperx"], manager.Active.Select(p => p.Id));
        Assert.Same(typeof(DualSensePlugin), manager.Active[0].GetType()); // still the built-in one
    }

    [Fact]
    public void Broken_plugins_are_listed_with_an_error_and_never_loaded()
    {
        AddCommunity(folder: "Wrong", id: "other");
        Directory.CreateDirectory(Path.Combine(User, "Empty"));
        var settings = new InMemorySettingsStore();
        settings.Update(s => s.Plugins.Enabled = ["other"]);
        using var manager = new PluginManager(User, [], settings);

        Assert.Empty(manager.Active);
        Assert.Equal(2, manager.Plugins.Count);
        Assert.All(manager.Plugins, p => Assert.NotNull(p.Error));
    }
}

public class DeviceServiceTests
{
    private const string PadBt = @"\\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&0002054c_PID&0ce6#9&2c3d&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";
    private const string Dongle = @"\\?\HID#VID_03F0&PID_02CC&MI_03&Col05#d&98fa969&0&0004#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    /// <summary>Recognizes the DualSense with a fixed battery.</summary>
    private sealed class PadPlugin : IDevicePlugin, IBatteryCapability
    {
        private readonly DualSensePlugin _real = new();
        public BatteryReading? Battery { get; set; } = new(60, false);
        public string Id => "pad";
        public string Name => "Pad";
        public IEnumerable<DetectedDevice> Detect(IReadOnlyList<HidInterface> interfaces) => _real.Detect(interfaces);
        public Task<BatteryReading?> ReadBatteryAsync(DetectedDevice device, CancellationToken ct) => Task.FromResult(Battery);
    }

    private sealed class ThrowingPlugin : IDevicePlugin
    {
        public string Id => "bad";
        public string Name => "Bad";
        public IEnumerable<DetectedDevice> Detect(IReadOnlyList<HidInterface> interfaces) => throw new InvalidOperationException();
    }

    [Fact]
    public async Task Devices_appear_after_debounce_with_battery_and_a_failing_plugin_is_skipped()
    {
        var time = new FakeTimeProvider();
        var hid = new FakeHid();
        var pad = new PadPlugin();
        using var service = new DeviceService([new ThrowingPlugin(), pad], hid, time: time);
        var presence = new List<int>();
        service.PresenceChanged += (_, next) => presence.Add(next.Count);

        hid.Set(PadBt, Dongle);
        Assert.Empty(service.Present);
        time.Advance(TimeSpan.FromSeconds(2));

        var device = Assert.Single(service.Present);
        Assert.Equal("pad/controller", device.Id);
        Assert.Equal(DeviceConnection.Bluetooth, device.Connection);
        Assert.Equal([1], presence);

        await service.LastRefresh!;
        Assert.Equal(new BatteryReading(60, false), Assert.Single(service.Devices).Battery);

        hid.Set();
        time.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(service.Devices);
        Assert.Equal([1, 0], presence);
    }

    [Fact]
    public void Flapping_during_power_on_reports_one_change()
    {
        var time = new FakeTimeProvider();
        var hid = new FakeHid();
        using var service = new DeviceService([new PadPlugin()], hid, time: time);
        var count = 0;
        service.PresenceChanged += (_, _) => count++;

        foreach (var on in new[] { true, false, true, false, true })
        {
            if (on) hid.Set(PadBt); else hid.Set();
            time.Advance(TimeSpan.FromMilliseconds(400));
        }
        time.Advance(TimeSpan.FromSeconds(3));

        Assert.Equal(1, count);
    }

    [Fact]
    public void HyperX_dongle_is_one_headset_whatever_the_number_of_collections()
    {
        var found = new HyperXCloudPlugin().Detect([
            HidInterface.Parse(Dongle),
            HidInterface.Parse(Dongle.Replace("Col05", "Col04")),
            HidInterface.Parse(Dongle.Replace("MI_03", "MI_00")),
        ]).ToList();
        var headset = Assert.Single(found);
        Assert.Equal(DeviceKind.Headset, headset.Kind);
        Assert.Equal(2, headset.Paths.Count);
    }
}
