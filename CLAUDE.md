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
| `src/Couch.Core` | UI-free logic: `Modes/ModeService` (preset activation: display → audio → Steam; a failed step does not stop the next ones), `Automation/` (reacting to the controller), `Pairing/` (phone pairing), `Settings/` (`CouchSettings`, `SettingsStore` with atomic writes). Windows services live in `Windows/` behind the interfaces in `Services/Abstractions.cs`. |
| `src/Couch.Host` | WinForms + WebView2. `CouchRuntime` holds all services. `Web/Servers.cs` contains two servers: a local one for the window (127.0.0.1, random port, token kept only in memory) and a LAN one for the phone (port 47900, only when phone control is enabled). `Web/Api.cs` holds the endpoints, `StateBuilder` assembles the client state, `StateHub` pushes it over the `/ws` WebSocket. |
| `src/Couch.Web` | React 19 + Vite + TypeScript. `desktop/` is the window (`/app`), `phone/` is the phone (`/m`), `shared/` is common code (`api.ts`, `types.ts`, `i18n.tsx`, `theme.ts`, `ui.tsx`, `styles.css`). The build is embedded into `Couch.exe` as embedded resources. |
| `tests/Couch.Core.Tests` | Logic tests with fake services (`Fakes.cs`) and `FakeTimeProvider`. |
| `tools/theme-builder` | Development only, never built. Renders the real screens with `mock.ts` and supports `?view=…&mode=light&lang=en`. `publish.ps1` fails if its code ends up in `wwwroot`. |

Data flow: the UI calls REST (`PUT /api/settings`, `PUT /api/modes/{id}`, …). The server saves the settings, `SettingsStore.Changed` →
`StateHub` broadcasts the new state to all clients. The UI updates its state optimistically and adopts the server's state when the message arrives.

## Conventions

- **Everything in the repository is in English:** code, identifiers, comments, XML docs, logs, exception messages, build
  scripts, the dev tools, tests, documentation and commit messages. Czech exists only as a UI language (see the next point)
  and in data that has to match Czech Windows or Steam (e.g. the audio device name "Sluchátka", the Big Picture window title).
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
- Logs: `%APPDATA%\Couch\logs`, daily files, 7 days, at most 10 MB per day (`Platform/FileLogger.cs`).

## UI designs

Screen mockups are on the Couch / UI canvas: https://claude.ai/artifact/9vtFfxRbwmUCeg6Y6nbJcA.
Design a new look or a larger UI change there first, and implement it only after the user approves.

Screenshots in `docs/screenshots/` come from the theme-builder (`?lang=en`) captured in headless Edge with
`--force-device-scale-factor=2`. The window is captured at 1100 × 720, phones side by side at 390 × 844. Refresh them after a visible UI change.

## Git

- Commits are in English and short (see global instructions). Work happens on branches (`feat/…`) and goes into `master` via merge or PR.
- Commit and push only when the user asks.

## Versioning

The single source of the version is `<Version>` in `Directory.Build.props` (SemVer `MAJOR.MINOR.PATCH`).
`build/publish.ps1` reads it from there and passes it to the installer (`installer/couch.iss`). It reaches the UI via `StateBuilder`.

Every app change must bump the version, in the same commit as the change itself:

- **PATCH** (0.1.0 → 0.1.1): a bug fix or a small tweak without a new feature.
- **MINOR** (0.1.1 → 0.2.0): a new feature or a visible change in behavior. PATCH resets to zero.
- **MAJOR**: only when the user explicitly says so. While we are below 1.0.0, do not bump it.

Rules:

- Change the version only in `Directory.Build.props`. Do not edit the default `AppVersion` in `couch.iss` or examples in comments.
- One branch or PR means one bump. If the branch has already bumped the version relative to `master`, do not bump it again in later commits. At most, raise a PATCH bump to MINOR if a feature was added.
- Changes that do not affect the app (documentation, `CLAUDE.md`, `.gitignore`, `.claude/` settings, tests alone, `tools/`, screenshots) do not bump the version.
- `version` in `src/Couch.Web/package.json` is unused; ignore it.

## Git tags

Every released version gets an annotated tag `vMAJOR.MINOR.PATCH` (e.g. `v0.2.0`), pushed to `origin`:

```
git tag -a v0.2.0 -m "Couch 0.2.0" <commit>
git push origin v0.2.0
```

- Tag the commit on `master` that already contains the version bump, i.e. after the branch or PR is merged. For a squash or merge commit, tag the resulting commit on `master`, not the branch commit.
- The tag version must match `<Version>` in `Directory.Build.props` in the tagged commit.
- Never move or delete an existing tag. If something went wrong, release the next PATCH version.
- Push only the specific tag (`git push origin vX.Y.Z`), not `git push --tags`.
