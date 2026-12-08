# Couch — instructions for Claude Code

Couch is a Windows tray app. It switches the PC between desk gaming and couch gaming: display, audio and Steam.
It also starts when a DualSense controller is turned on, and it can be controlled from a phone over the home network. The user-facing overview is in `README.md`.

## Commands

```powershell
dotnet test tests/Couch.Core.Tests                 # unit tests (xUnit)
dotnet build src/Couch.Host                        # Couch.exe; the first build also builds the web
npm run build          # in src/Couch.Web: typecheck + build into src/Couch.Host/wwwroot
npm run typecheck      # in src/Couch.Web
npm run theme-builder  # in src/Couch.Web: color tuning at http://localhost:5180/ with a fake backend
powershell -ExecutionPolicy Bypass -File build/publish.ps1   # tests, single-file exe, installer
```

- A Debug build of the Host does not rebuild the web when `wwwroot` already exists. After a change in `src/Couch.Web`, run `npm run build`.
- After a C# change, verify with `dotnet build` and `dotnet test`. After a web change, verify with `npm run build`, because `tsc` is strict.
- The user may already have another Vite dev server running. A second one starts only with `--bypass-lock`. Do not kill their processes.

## Architecture

| Project | Contents |
| --- | --- |
| `src/Couch.Devices` | The device plugin SDK, no dependency on the rest of Couch: `IDevicePlugin` (detects its devices among the present HID interfaces), capabilities such as `IBatteryCapability`, `HidInterface` (VID/PID parsed from the path), `Hid` (open, read, write, feature reports). |
| `plugins/<Name>` | Sources of the built-in device plugins (`DualSense`, `HyperX`): `Couch.Plugins.<Name>.csproj`, `plugin.json` (embedded into the DLL as a resource), the plugin class. The Host references them, so they are part of `Couch.exe`, and `CouchRuntime` hands their assemblies to `PluginManager`. Community plugins have the same shape but live outside the repo, in `%APPDATA%\Couch\plugins\<Name>\`. |
| `src/Couch.Core` | UI-free logic: `Modes/ModeService` (preset activation: display → audio → Steam; a failed step does not stop the next ones), `Devices/` (`PluginManager`: built-in plugins run unless listed in `settings.plugins.disabled`; community plugin folders in `%APPDATA%\Couch\plugins` load only when listed in `settings.plugins.enabled`, each into its own collectible `PluginLoadContext`; `DeviceService`: debounced presence from the active plugins plus battery reads every minute), `Automation/` (reacting to any controller), `Pairing/` (phone pairing), `Settings/` (`CouchSettings`, `SettingsStore` with atomic writes). Windows services live in `Windows/` behind the interfaces in `Services/Abstractions.cs`. |
| `src/Couch.Host` | WinForms + WebView2. `CouchRuntime` holds all services. `Web/Servers.cs` contains two servers: a local one for the window (127.0.0.1, random port, token kept only in memory) and a LAN one for the phone (port 47900, only when phone control is enabled). `Web/Api.cs` holds the endpoints, `StateBuilder` assembles the client state, `StateHub` pushes it over the `/ws` WebSocket. |
| `src/Couch.Web` | React 19 + Vite + TypeScript. `desktop/` is the window (`/app`), `phone/` is the phone (`/m`), `shared/` is common code (`api.ts`, `types.ts`, `i18n.tsx`, `theme.ts`, `ui.tsx`, `styles.css`). The build is embedded into `Couch.exe` as embedded resources. |
| `tests/Couch.Core.Tests` | Logic tests with fake services (`Fakes.cs`) and `FakeTimeProvider`. |
| `tools/theme-builder` | Development only, never built. Renders the real screens with `mock.ts` and supports `?view=…&mode=light&lang=en`. `publish.ps1` fails if its code ends up in `wwwroot`. |

Data flow: the UI calls REST (`PUT /api/settings`, `PUT /api/modes/{id}`, …). The server saves the settings, `SettingsStore.Changed` →
`StateHub` broadcasts the new state to all clients. The UI updates its state optimistically and adopts the server's state when the message arrives.

## Conventions

- **Czech only in the UI and in matching data:** logs, exception messages, build scripts and the dev tools are English too.
  Czech exists only as a UI language (see the next point) and in data that has to match Czech Windows or Steam (e.g. the
  audio device name "Sluchátka", the Big Picture window title).
- **UI texts always exist in both languages (cs, en).** Web texts are in `src/Couch.Web/src/shared/i18n.tsx` (the `cs`
  and `en` objects have the same shape, type `Dict`). Messages from the PC (tray, API errors, step results) are in
  `src/Couch.Core/Localization/Texts.cs`. The installer has both languages in `[CustomMessages]` in `installer/couch.iss`.
  Czech texts address the user informally ("nastavíš", "vyber").
- **Shared types exist twice:** C# enums and classes in `Couch.Core/Settings/CouchSettings.cs` and their TS counterparts
  in `shared/types.ts`. JSON is camelCase, enums are strings (`CouchJson.Configure`). When changing them, update both sides.
- **New setting:** a field in `CouchSettings` with a sensible default (an old `settings.json` does not have it), a patch
  in `PUT /api/settings`, state in `StateBuilder`, a type in `types.ts`, texts in both languages, tests.
- **The look is pixel art:** Press Start 2P for headings and the logo, IBM Plex Sans for the UI, JetBrains Mono for numbers.
  Corners are sharp (`border-radius: 0`) and icons are SVGs with `shape-rendering="crispEdges"` (`PX` / `Icon` in `ui.tsx`).
  No emoji, no rounded corners.
- **Colors only via CSS variables** from `styles.css`. Mode and color are driven by `data-mode` and `data-color` on `<html>`. Every
  color has a dark and a light variant with verified contrast (text ≥ 4.5 : 1); verify any new combination too.
- **Accessibility:** real `<button>`, `<label>`, `aria-*`, keyboard control, targets ≥ 44 px.
- **Security:** the local token is never persisted. Phone tokens are stored in settings only as SHA-256 hashes. The LAN server
  must not run when phone control is disabled. New phone endpoints belong only among those that require pairing.
- **Device plugins:** device-specific code (VID/PID, report formats) lives only in `plugins/`, never in Core, Host or the web.
  The UI shows devices generically by kind (`controller`, `headset`, `mouse`, `keyboard`, `other`) and shows only what the
  plugin's capabilities provide. A new capability = an interface in `Couch.Devices`, its use in `DeviceService`, the state in
  `StateBuilder` and `types.ts`. A plugin catches its own I/O errors; `DeviceService` still isolates one that throws.
  `plugin.json` declares `kinds` for the icon in Settings → Plugins. Community plugins are external code: none is enabled
  by default, a disabled one is never loaded (only its `plugin.json` is read), and none may take a built-in plugin's id.
  Enabling, disabling or reloading plugins (`/api/plugins/*`, `settings.plugins`) is available only to the local window, never the
  phone. Changing the SDK in `Couch.Devices` breaks plugins built against the old one; keep it backwards compatible.
- Logs: `%APPDATA%\Couch\logs`, daily files, 7 days, at most 10 MB per day (`Platform/FileLogger.cs`).

## UI designs

Screen mockups are on the Couch / UI canvas: https://claude.ai/artifact/9vtFfxRbwmUCeg6Y6nbJcA.
Design a new look or a larger UI change there first, and implement it only after the user approves.

Screenshots in `docs/screenshots/` come from the theme-builder (`?lang=en`) captured in headless Edge with
`--force-device-scale-factor=2`. The window is captured at 1100 × 720, phones side by side at 390 × 844. Refresh them after a visible UI change.

## Versioning

The single source of the version is `<Version>` in `Directory.Build.props` (SemVer `MAJOR.MINOR.PATCH`).
`build/publish.ps1` reads it from there and passes it to the installer (`installer/couch.iss`). It reaches the UI via `StateBuilder`.

Every app change must bump the version together with the change:

- **PATCH** (0.1.0 → 0.1.1): a bug fix or a small tweak without a new feature.
- **MINOR** (0.1.1 → 0.2.0): a new feature or a visible change in behavior. PATCH resets to zero.
- **MAJOR**: only when the user explicitly says so. While we are below 1.0.0, do not bump it.

Rules:

- Change the version only in `Directory.Build.props`. Do not edit the default `AppVersion` in `couch.iss` or examples in comments.
- Changes that do not affect the app (documentation, `CLAUDE.md`, `.gitignore`, `.claude/` settings, tests alone, `tools/`, screenshots) do not bump the version.
- `version` in `src/Couch.Web/package.json` is unused; ignore it.
