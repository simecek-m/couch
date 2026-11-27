# Couch

A Windows system tray app that switches your PC between desk gaming and couch gaming in a single step,
and can be controlled from your phone over the home network.

- **Couch and Desk modes**: each one sets the display (monitor / TV / both), the default audio output (headset / TV)
  and Steam (leave as is / window / Big Picture). Activation runs in the order display → audio → Steam; a failure in
  one step does not stop the others.
- **DualSense automation**: turning the controller on / off activates the selected mode (optionally Bluetooth only).
- **Battery** of the HyperX Cloud III S Wireless headset (via USB dongle) and the DualSense in the bottom-left corner
  of the window, including charging state. Neither device reports changes on its own, so they are polled once a minute
  and right after the controller connects.
- **Phone** (web app at `http://<PC>:47900/m/`): modes, volume, touchpad with gestures, keyboard and shortcuts.
  Pairing via QR code, confirmed with a four-digit code on the PC.
- **Appearance**: dark, light or system mode and eight accent colors, shared by the PC window and the phone.
  Each color has its own shade for dark and light mode with checked contrast.

## Structure

| Project | Contents |
| --- | --- |
| `src/Couch.Core` | Logic (modes, automation, pairing, settings) and Windows services: CCD API, Core Audio + `IPolicyConfig`, Steam, HID notifications, `SendInput` |
| `src/Couch.Host` | `Couch.exe`: tray, WebView2 window, local API (127.0.0.1, always on) and the phone server (LAN, only when enabled) |
| `src/Couch.Web` | React + Vite + TypeScript: desktop at `/app`, phone at `/m`; the build is embedded into `Couch.exe` |
| `tests/Couch.Core.Tests` | Unit tests of the logic with fake services |
| `tools/theme-builder` | Dev-only tool for tuning colors on the real screens with a fake backend; never part of the build |
| `installer/couch.iss` | Installer (Inno Setup 6) |

## Requirements

- .NET SDK 10, Node.js 20+
- Windows 10 1809+ / 11 with Microsoft Edge WebView2 Runtime
- Inno Setup 6 for the installer (`winget install JRSoftware.InnoSetup`)

## Development

```powershell
dotnet test tests/Couch.Core.Tests
dotnet build src/Couch.Host          # the first build also builds the web app (npm ci + npm run build)
src/Couch.Host/bin/Debug/net10.0-windows/Couch.exe
```

After changing the web app: run `npm run build` in `src/Couch.Web` (a Debug build of the Host does not rebuild the
web app, only when `wwwroot` is missing).

Tuning colors: run `npm run theme-builder` in `src/Couch.Web` and open `http://localhost:5180/`. It renders the desktop
and phone screens in dark and light mode with a fake backend (Couch.exe does not need to run) and exports the changed
CSS variables. It lives outside `src/Couch.Web`, so it is never built or shipped; `build/publish.ps1` also fails if its
code shows up in `wwwroot`. Details in [tools/theme-builder/README.md](tools/theme-builder/README.md).

Environment variables for development and tests (not set in normal use):

| Variable | Purpose |
| --- | --- |
| `COUCH_DATA_DIR` | Folder for settings and logs instead of `%APPDATA%\Couch` |
| `COUCH_LOCAL_PORT` | Fixed port for the local interface |
| `COUCH_DEV_TOKEN` | Fixed local token; the desktop UI can then be opened in a browser at `http://127.0.0.1:<port>/app/#token=<token>` |
| `COUCH_SKIP_FIREWALL=1` | Do not create the firewall rule (no UAC prompt) |

## Release

```powershell
powershell -ExecutionPolicy Bypass -File build/publish.ps1
```

Runs the tests, publishes `artifacts/publish/Couch.exe` (self-contained, win-x64, single file) and, if Inno Setup is
installed, builds `artifacts/CouchSetup-<version>.exe`. Uninstalling removes both the run-at-login entry and the
firewall rule.

## Data on the PC

- `%APPDATA%\Couch\settings.json`: settings (modes, controller, device assignments, appearance, paired phones stored only as a SHA-256 hash of the token)
- `%APPDATA%\Couch\logs`: logs, last 7 days
- `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Couch`: run at login
- Windows Firewall rule "Couch Remote Control" (private profile only), when phone control is enabled

## Known limitations

- `SendInput` cannot control the UAC prompt or the lock screen; windows running as administrator only when Couch itself runs as administrator.
- The phone communicates over unencrypted HTTP; the token could in theory be sniffed on the home Wi-Fi.
- `IPolicyConfig` is not a public API and may change in future Windows versions.
- Without a service worker, the phone web app does not open offline (without the PC there is nothing to control anyway).
- On iOS, an app added to the home screen has storage separate from Safari; the token is therefore stored both in
  `localStorage` and in a cookie, which iOS carries over when adding to the home screen. It still needs to be verified
  on a real iPhone that the home-screen app stays paired.
- The firewall rule is created and removed with a UAC confirmation (Couch runs without elevated privileges).
