# Couch

Windows utility to comfortably switch between desk and couch gaming.
Turn on the controller and the screen and sound switch to the TV, with Steam in Big Picture mode.

## Features

### 1. Two presets, Television and Computer

Each one sets the display (monitor / TV / both), the audio output (headphones / TV) and apps: Steam
(ignore / window / Big Picture / quit), in that order. A failed step doesn't stop the rest.

![Main window with the Television preset active](docs/screenshots/desktop.png)

### 2. Controller automation

Turning a DualSense on or off runs the chosen preset; cable connections can be ignored, for example while charging.

![Settings, Controller section](docs/screenshots/settings-controller.png)

### 3. Batteries

Battery levels of the DualSense and the HyperX Cloud III S Wireless headset, including charging, shown with the
connected devices in the main window. A low battery is highlighted.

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
- **Controller:** which preset to run when the DualSense is turned on or off, and whether a cable connection counts.
- **Devices:** which display is the monitor and which is the TV, and which audio outputs are the headphones and the
  TV, in case Couch can't tell them apart by name.
- **Phone:** turning the phone remote on or off, the address it runs at, paired phones and pairing a new one.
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
| `src/Couch.Core` | Logic (presets, automation, pairing, settings) and Windows services: CCD API, Core Audio, Steam, HID, `SendInput` |
| `src/Couch.Host` | `Couch.exe`: tray, WebView2 window, local API and the phone server |
| `src/Couch.Web` | React + Vite + TypeScript UI: desktop at `/app`, phone at `/m`, embedded into `Couch.exe` |
| `tests/Couch.Core.Tests` | Unit tests with fake services |
| `tools/theme-builder` | Dev-only preview of the real screens with a fake backend, for colors and screenshots ([README](tools/theme-builder/README.md)) |
| `installer/couch.iss` | Inno Setup 6 installer |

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
