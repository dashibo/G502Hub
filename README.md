# G502 Hub for Windows 11

**English** · [Deutsch](README.de.md)

An unofficial, lightweight alternative to Logitech G HUB for the **Logitech G502 HERO (USB 046d:c08b)**.
Windows port of [Ahmedxsaad/g502-hub](https://github.com/Ahmedxsaad/g502-hub) (Linux).
A native .NET 10 / WPF app that talks HID++ 2.0 directly to the mouse: no Logitech services,
no account, no telemetry, no drivers, no admin rights.

[![Support me on Ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/devnull53891)

**Download:** [latest release](https://github.com/dashibo/G502Hub/releases/latest)
- `G502Hub-Setup.exe` — installer: pick a folder, Start menu entry, optional desktop shortcut and autostart. No admin rights needed. Run it again to update: it detects the installed version, closes a running G502 Hub and starts it again afterwards.
- `G502Hub.exe` — portable, a single file that runs from anywhere (no .NET installation needed); it can install itself from Settings › Installation.

## Features

- **Lighting (LIGHTSYNC):** DPI LEDs and logo, stored on the mouse, with live preview.
- **Live effects** while the app runs: screen colors, audio visualizer, color wave, DPI colors, cover colors of the current game, album or video.
- **DPI:** up to 5 levels, sniper DPI, report rate.
- **Button assignments** on two layers (normal and G-Shift): mouse functions, keys and shortcuts, media keys, macros.
- **Macros:** build or record them; stored on the mouse, or run by the app (type text in any keyboard layout, repeat while held, toggle).
- **Profiles:** the 5 profiles on the mouse, export, import, copy, reset, automatic backups.
- **Rules for games and apps:** switch profile and lighting automatically by program, game folder (Steam, Epic and GOG games are detected), window title or the media that is playing.
- **Notification area:** start with Windows, DPI and profile popups, quick menu.
- **Install for your user only** (no admin), uninstall from Windows Settings › Apps.
- **Update check** against GitHub Releases (off until you turn it on); an update is installed only if its SHA-256 checksum matches.
- **English and German**, switchable under Settings › Language, takes effect at once.

Full feature list (German): [docs/FEATURES.md](docs/FEATURES.md) · Roadmap (German): [docs/ROADMAP.md](docs/ROADMAP.md)

## Install

**Setup:** `G502Hub-Setup.exe` installs for your user only (no admin rights), by default into
`%LOCALAPPDATA%\Programs\G502Hub`; any folder you can write to works (not *Program Files*: the
app updates itself there). It adds a Start menu entry and an entry under Windows Settings › Apps,
where you can remove it again. Running a newer Setup updates the installed copy in place.

**Portable:** `G502Hub.exe` runs from anywhere. **Settings › Installation › Install** copies it to
`%LOCALAPPDATA%\Programs\G502Hub` the same way.

Settings, rules, macros and backups are kept in `%APPDATA%\G502Hub`; when uninstalling you are
asked whether to keep them. Uninstalling removes only the app's own files from its folder.

**Start with Windows** is a task in the Task Scheduler (“G502Hub Autostart (*user*)”): it starts the
app 5 seconds after you sign in, without admin rights, also on battery. Up to 0.5.1 it was an entry
under `HKCU\…\Run`, which Windows skipped at sign-in on some PCs; such an entry is turned into the
task by the app when it starts and by Setup on an update.

Command line: `--tray` (start hidden in the notification area, used by autostart), `--exit`
(quit the running instance cleanly), `--page <page>` (open a page, e.g. `games`, `settings`),
`--uninstall` (remove the installed copy).

## Safety

- Before the first change of every session: a full backup to `%LOCALAPPDATA%\G502Hub\backups\`
  (same JSON format as the Linux version).
- Only user sectors are written, never ROM; the directory last; every write is read back.
- Read-modify-write: unknown bytes are kept.
- Live preview only in the mouse's RAM; “Save” writes to flash.

## Notes

- **G HUB leftovers:** `logi_lamparray_service` and Windows “Dynamic Lighting” can access the
  mouse at the same time. The app warns when they are running. G502 Hub does not need Dynamic
  Lighting: Settings › Personalization › Dynamic Lighting › Off.
- HID++ trace of every packet: `G502HUB_TRACE=1` (CLI, stderr) or `G502HUB_TRACE_FILE=<file>` (also for the app).
- Quirks of the mouse (FW U1 74.00) the code handles: replies sometimes arrive twice;
  `setCurrentProfile` and `memoryWriteEnd` are answered a second time ~30 ms later and the mouse
  drops requests in between; `memoryWrite` reports a block counter; in onboard mode it rejects `setReportRate`.

## Build

```powershell
dotnet build G502Hub.slnx
```

```powershell
dotnet test tests/G502Hub.Core.Tests
```

Hardware tests (they write to the mouse; close the app first):

```powershell
$env:G502HUB_HARDWARE=1; dotnet test tests/G502Hub.Core.Tests --filter HardwareTests
```

Run the app or the CLI:

```powershell
dotnet run --project src/G502Hub.App
```

```powershell
dotnet run --project src/G502Hub.Cli -- info
```

Portable EXE (one file, no .NET installation needed):

```powershell
dotnet publish src/G502Hub.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist
```

### Translations

German is the source language: texts are written in German in the code and the XAML, and
[`src/G502Hub.Core/Localization/en.json`](src/G502Hub.Core/Localization/en.json) maps them to
English. A test checks that every text has an English entry.

### Releases

A version tag builds and publishes the EXE (`.github/workflows/release.yml`):

```powershell
git tag v0.5.0
```

```powershell
git push origin v0.5.0
```

The release contains `G502Hub-Setup.exe` (built with [Inno Setup](https://jrsoftware.org/isinfo.php)
from [`installer/G502Hub.iss`](installer/G502Hub.iss)), `G502Hub.exe` and `G502Hub.exe.sha256`.
Running the workflow by hand makes a test build (artifact, no release). The app's update check reads
`releases/latest` of this repository. The version comes from the tag; locally it is set in `Directory.Build.props`.

Dependency: [NAudio](https://github.com/naudio/NAudio) (MIT) for the audio visualizer.

## Project layout

```
src/G502Hub.Core   HID (Win32), HID++ transport, G502 features, onboard codec, backups, rules, translations
src/G502Hub.Cli    command line tool g502hub
src/G502Hub.App    WPF app (MVVM without a framework)
installer/         Inno Setup script and its pictures (make-images.ps1)
tests/             xUnit; fixtures are real c08b memory dumps
docs/              feature list, roadmap (German)
design/            UI design canvas, app screenshots
```

## Support

G502 Hub is free. If you'd like to support its development: [ko-fi.com/devnull53891](https://ko-fi.com/devnull53891) — the button is also in the app under **INFO**.

## License

GPL-3.0 (derived from g502-hub). The mouse shown in the app is an original vector drawing;
no Logitech photo or logo is included. Logitech, G502 and G HUB are trademarks of Logitech.
