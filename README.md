# Couch

Windows utility to comfortably switch between desk and couch gaming.
Turn on the controller and the screen and sound switch to the TV, with Steam in Big Picture mode.

## Features

### 1. Two presets, Television and Computer

Each one sets the display (monitor / TV / both), the audio output (headphones / TV) and apps: Steam
(ignore / window / Big Picture / quit), in that order. A failed step doesn't stop the rest.

![Main window with the Television preset active](docs/screenshots/desktop.png)

### 2. Controller automation

Turning a controller on or off runs the chosen preset; cable connections can be ignored, for example while charging.

![Settings, Controller section](docs/screenshots/settings-controller.png)

### 3. Plugins

Device support comes from plugins. The DualSense (and DualSense Edge) and the HyperX Cloud III S Wireless headset are
built in; other devices can be added as community plugins, with no new Couch build. Each plugin can be turned on or
off in Settings → Plugins. See [Device plugins](#device-plugins).

![Settings, Plugins section](docs/screenshots/settings-plugins.png)

The connected devices and their battery levels, including charging, are shown in the main window and on the phone. A
low battery is highlighted.

![Connected devices with battery levels](docs/screenshots/batteries.png)

### 4. Phone remote

Open `http://<PC>:47900/m/` on a phone in the same Wi-Fi: presets, volume, touchpad with gestures, keyboard and
shortcuts. Paired by a QR code or a six-character code, then a four-digit code confirmed on the PC.

![Phone remote: presets, control, keyboard and confirming the pairing code](docs/screenshots/phone.png)

### 5. Dark, light or system mode

Eight accent colors, shared by the PC window and the phone. Dark suits a TV in a dim room, light suits a monitor
during the day, and System follows the Windows setting. Each color has a shade tuned for both modes, so text and
buttons stay readable in either one. Changes apply right away, without a restart.

![Settings, Appearance section in dark mode](docs/screenshots/settings.png)

![Settings, Appearance section in light mode](docs/screenshots/settings-light.png)

### 6. Settings in one place

Settings open from the gear next to the logo and are split into sections:

- **General:** language (Czech or English, for the window and the phone) and starting with Windows.
- **Appearance:** mode and accent color.
- **Controller:** which preset to run when a controller is turned on or off, and whether a cable connection counts.
- **Devices:** which display is the monitor and which is the TV, and which audio outputs are the headphones and the
  TV, in case Couch can't tell them apart by name.
- **Phone:** turning the phone remote on or off, the address it runs at, paired phones and pairing a new one.
- **Plugins:** built-in and community device plugins, each turned on or off with a tick, the plugin folder and a
  reload.
- **About:** version, release date, links to the source code and issues, and a shortcut to the log folder.

![Settings, Devices section](docs/screenshots/settings-devices.png)

## Install

Download `CouchSetup-<version>.exe` from [Releases](https://github.com/simecek-m/couch/releases) and run it.
Couch starts with Windows and waits in the notification area. Requires Windows 10 1809+ or 11 with the
Microsoft Edge WebView2 Runtime (preinstalled on Windows 11).

Data lives in `%APPDATA%\Couch`: `settings.json` and `logs\` with the last 7 days, at most 10 MB a day
(Settings → About → Open log folder). Phone control adds a Windows Firewall rule for private networks; uninstalling
removes it together with the run-at-login entry.

## Development

Needs the .NET 10 SDK and Node.js 20+.

```powershell
dotnet test tests/Couch.Core.Tests
dotnet build src/Couch.Host                      # first build also builds the web app
src/Couch.Host/bin/Debug/net10.0-windows/Couch.exe
```

A Debug build embeds the web app only when `wwwroot` is missing; after changing it, run `npm run build` in
`src/Couch.Web`.

| Path | Contents |
| --- | --- |
| `src/Couch.Devices` | Device plugin SDK: `IDevicePlugin`, capabilities, HID helpers |
| `plugins/<Name>` | Device plugins, one per folder (see [Device plugins](#device-plugins)) |
| `src/Couch.Core` | Logic (presets, automation, pairing, settings) and Windows services: CCD API, Core Audio, Steam, HID, `SendInput` |
| `src/Couch.Host` | `Couch.exe`: tray, WebView2 window, local API and the phone server |
| `src/Couch.Web` | React + Vite + TypeScript UI: desktop at `/app`, phone at `/m`, embedded into `Couch.exe` |
| `tests/Couch.Core.Tests` | Unit tests with fake services |
| `tools/theme-builder` | Dev-only preview of the real screens with a fake backend, for colors and screenshots ([README](tools/theme-builder/README.md)) |
| `installer/couch.iss` | Inno Setup 6 installer |

### Device plugins

Device support comes from plugins. There are two kinds:

- **Built-in** plugins are part of `Couch.exe`, their sources are in `plugins/`: `plugins/DualSense` (DualSense and
  DualSense Edge, battery) and `plugins/HyperX` (Cloud III S Wireless dongle, battery). They run by default and can be
  turned off.
- **Community** plugins are a folder with a DLL and a `plugin.json` in `%APPDATA%\Couch\plugins\<Name>\`
  (Settings → Plugins → *Open plugin folder*). Adding or updating one needs no new Couch build.

Settings → Plugins lists both groups separately, each plugin with the icon of the device kind it handles (green when
running, red when it failed, gray when off), its version and description. **A community plugin is off until you
tick it.** It runs its code inside Couch, so until then Couch reads only its `plugin.json`. Unticking unloads it. To
add or update one, copy its folder into the plugin folder and press *Reload*; enabled plugins reload from disk, with
no restart. A folder with a broken `plugin.json`, a community plugin that takes a built-in plugin's `id`, or a plugin
that fails to load shows its error there and in the log (`Plugin … loaded` / `failed to load`).

In `settings.json`, `plugins.enabled` lists the community plugins turned on and `plugins.disabled` the built-in ones
turned off.

**Writing a plugin**

1. Find the device's IDs: Device Manager → the device → Details → Hardware Ids (`HID\VID_054C&PID_0CE6…`). Over
   Bluetooth the path reads `…_VID&0002054C_PID&0CE6…`; `HidInterface` parses both. Some devices expose several
   interfaces (`MI_03`) and collections (`Col05`); only one of them may accept queries.
2. In a clone of this repo, create `plugins/<Name>/Couch.Plugins.<Name>.csproj` containing just
   `<Project Sdk="Microsoft.NET.Sdk" />`. `plugins/Directory.Build.props` adds the target framework and the
   reference to `src/Couch.Devices`. It keeps the build output to your DLL and `plugin.json`, because Couch provides
   the SDK itself.
3. Add `plugins/<Name>/plugin.json`. The `id` must match the plugin's `Id`, `assembly` is the DLL's file name and
   `kinds` (`controller`, `headset`, `mouse`, `keyboard`, `other`) picks the icon in Settings → Plugins:

   ```json
   {
     "id": "mypad",
     "name": "Vendor MyPad",
     "version": "1.0.0",
     "kinds": ["controller"],
     "assembly": "Couch.Plugins.MyPad.dll",
     "description": "MyPad over USB or Bluetooth: connection and battery.",
     "author": "you"
   }
   ```

4. Add a public class with a parameterless constructor implementing `IDevicePlugin`:

   ```csharp
   using Couch.Devices;

   namespace Couch.Plugins.MyPad;

   public sealed class MyPadPlugin : IDevicePlugin, IBatteryCapability
   {
       public string Id => "mypad";          // unique, lowercase, stays the same
       public string Name => "Vendor MyPad";  // for logs

       // Called after every HID arrival or removal. Return one result per physical device.
       public IEnumerable<DetectedDevice> Detect(IReadOnlyList<HidInterface> interfaces) =>
           interfaces.Where(h => h.Is(0x1234, 0x5678)).Take(1).Select(h => new DetectedDevice(
               "pad", "MyPad", DeviceKind.Controller,
               h.Bluetooth ? DeviceConnection.Bluetooth : DeviceConnection.Usb, [h.Path]));

       // Optional capability: called about once a minute and right after the device connects.
       public async Task<BatteryReading?> ReadBatteryAsync(DetectedDevice device, CancellationToken ct)
       {
           using var fs = Hid.Open(device.Paths[0], out var caps);
           if (fs is null) return new BatteryReading(null, false);
           var report = await Hid.ReadUntil(fs, caps.InputLength, (r, n) => r[0] == 0x01, TimeSpan.FromSeconds(1.5), ct);
           return report is null ? new BatteryReading(null, false) : new BatteryReading(report[10], (report[11] & 1) != 0);
       }
   }
   ```

5. Build it with `dotnet build plugins/MyPad -c Release` and copy the contents of
   `plugins\MyPad\bin\Release\net10.0-windows\` (the DLL and `plugin.json`) into `%APPDATA%\Couch\plugins\MyPad\`.
   Then press *Reload* in Settings → Plugins and tick it. Couch doesn't need rebuilding. To share the plugin, hand
   out that folder.
6. To make it built-in instead, add a `ProjectReference` to it in `src/Couch.Host/Couch.Host.csproj` and its
   assembly to the built-in list in `CouchRuntime`. `plugin.json` is then embedded into the DLL.

A community plugin gets its own load context: a DLL it depends on goes into its folder, while `Couch.Devices` and the
logging abstractions always come from Couch. Plugins are trusted code with the same rights as Couch. Settings →
Plugins says so, and only the PC window can turn one on or off, never the phone.

What the rest of Couch does with it:

- `Kind` picks the icon and wording in the UI (`Controller`, `Headset`, `Mouse`, `Keyboard`, `Other`). Every
  `Controller` takes part in the automation (turn on → preset). `Connection` decides whether "Wireless only"
  applies: `Bluetooth` and `Wireless` (the vendor's dongle) count as wireless, `Usb` doesn't.
- The UI shows only what the plugin implements. Today the only capability is `IBatteryCapability`; return a reading
  with `Percent = null` when the device doesn't answer (shown as off), or `null` when there is nothing to show.
- Presence is debounced for 2 s, so Bluetooth flapping while a device turns on causes one change.
- `Detect` should only look at the paths; do I/O in the capability methods and catch your own `IOException`s. A
  plugin that throws is logged and skipped, the others keep working. `Initialize(ILogger)` hands you a logger.
- HID devices are opened with shared access, so Steam and the vendor's software keep working alongside.

**Testing.** `tests/Couch.Core.Tests` references every plugin and sees its `internal` members. Keep report parsing
in a static method and test it with bytes captured from the real device (see `BatteryParsingTests` and
`DualSenseDetectTests` in `MiscTests.cs`). Then copy it into the plugin folder, enable it and check the log in
`%APPDATA%\Couch\logs`.
To try plugins without touching your real setup, set `COUCH_DATA_DIR` (see below); the plugin folder moves with it.

### Environment variables

| Variable | Purpose |
| --- | --- |
| `COUCH_DATA_DIR` | Folder for settings and logs instead of `%APPDATA%\Couch` |
| `COUCH_LOCAL_PORT` | Fixed port for the local interface |
| `COUCH_DEV_TOKEN` | Fixed local token; open the desktop UI at `http://127.0.0.1:<port>/app/#token=<token>` |
| `COUCH_SKIP_FIREWALL=1` | Skip the firewall rule (no UAC prompt) |

### Release

```powershell
powershell -ExecutionPolicy Bypass -File build/publish.ps1
```

Runs the tests, publishes a self-contained single-file `artifacts/publish/Couch.exe` stamped with today's date as the
release date (shown in Settings → About) and, with Inno Setup 6 installed (`winget install JRSoftware.InnoSetup`),
builds `artifacts/CouchSetup-<version>.exe`.

## Known limitations

- `SendInput` can't control the UAC prompt, the lock screen or elevated windows (unless Couch runs elevated).
- The phone talks to the PC over plain HTTP on the home network.
- `IPolicyConfig` (setting the default audio output) is not a public API and may break in a future Windows version.
- On iOS, pairing of a home-screen app relies on a cookie carried over from Safari; not yet verified on a real iPhone.

## License

[MIT](LICENSE) © 2026 Martin Šimeček
