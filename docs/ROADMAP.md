# G502 Hub für Windows 11 – Programmierplan

## Technologie-Entscheidung

| Thema | Wahl | Warum |
|---|---|---|
| Sprache / Runtime | **C# / .NET 10** (bereits installiert: SDK 10.0.404) | nativ unter Win11, schnelle Entwicklung, single-file EXE möglich |
| UI | **WPF** mit eigenem Dark-Theme | kein Fremd-Framework, volle Kontrolle über das G HUB-artige Layout, Vektorgrafik für die Maus |
| HID | **Win32 P/Invoke** (`setupapi.dll`, `hid.dll`, `CreateFile/ReadFile/WriteFile` overlapped) | null Abhängigkeiten, kein Treiber nötig – die HID++-Collection ist ohne Admin offen |
| Bildschirm-Capture (P2) | DXGI Desktop Duplication (via Vortice.Direct3D11) | niedrige Latenz, GPU-seitig herunterskalieren |
| Audio (P2) | WASAPI-Loopback (NAudio) | |
| Medien/Vordergrund (P4) | WinRT `GlobalSystemMediaTransportControlsSessionManager`, `SetWinEventHook` | |
| Tests | xUnit, Fixtures = echte c08b-Speicherabbilder aus dem Linux-Projekt | Byte-genaue Round-Trips |
| Lizenz | **GPL-3.0** | Port eines GPL-3.0-Projekts ist ein abgeleitetes Werk |

## Architektur

```
G502Hub.sln
├─ src/G502Hub.Core        Klassenbibliothek, kein UI
│  ├─ Hid/                 Win32-HID: Enumeration, HidDevice (overlapped I/O)
│  ├─ Hidpp/               HidppTransport (Framing, Reply-Matching, Fehler, Events)
│  ├─ Device/              G502 (Features 0x0001/0003/0005/2201/8060/8070/8100/8110), DeviceLock
│  ├─ Onboard/             Crc16, Binding, LedEffect, Profile, ProfileDirectory, Macro
│  ├─ Keys/                HID-Usage ↔ Name ↔ Windows-VK
│  └─ Services/            BackupService, (P2) LiveLightingEngine, (P4) RulesEngine
├─ src/G502Hub.Cli         Konsolen-Tool `g502hub` (info, dump, backup, restore, dpi, led …)
├─ src/G502Hub.App         WPF-App (MVVM ohne Framework: ObservableObject + RelayCommand)
│  ├─ Theme/               Farben, Styles (Rail, Segment, Choice, Card, Primary …)
│  ├─ Controls/            MouseView (Vektor-Maus mit leuchtenden Zonen), DpiTrack
│  └─ Pages/               Lighting, Assignments, Sensitivity, Profiles, Macros, Games, Settings, About
└─ tests/G502Hub.Core.Tests
```

Schichten: **UI → ViewModels → `DeviceSession` (Core) → `G502` → `HidppTransport` → `HidDevice`**.
`DeviceSession` hält die eine Verbindung, serialisiert alle Zugriffe auf einen Hintergrund-Thread,
macht das Sitzungs-Backup vor dem ersten Write und meldet Events (DPI-/Profilwechsel) an die UI.

### Windows-Besonderheit: HID-Collections
Interface 1 der Maus zerfällt unter Windows in mehrere Top-Level-Collections (`MI_01&COL01…COL05`).
HID++ short (Report 0x10, 7 Byte) und long (0x11, 20 Byte) liegen in **getrennten** Collections
(Usage-Page 0xFF00, Usage 1 bzw. 2). Die App öffnet die **Long-Collection** und sendet *alle*
Requests als Long-Report – das ist laut Protokoll immer erlaubt, und die c08b antwortet long.
Die Short-Collection wird zusätzlich nur lesend geöffnet (falls doch ein Short-Event kommt).

## Phasen

### Durchgehend: Verständlichkeit der Oberfläche
Gilt für jede Phase und jede neue Funktion – eine Funktion ist erst fertig, wenn man sie ohne Handbuch versteht:
- Jeder Button und jede Auswahl hat einen Tooltip, der sagt, was passiert.
- Fachbegriffe (Sniper, G-Shift, G9-Zyklus, Abfragerate, Onboard) werden dort erklärt, wo sie auftauchen.
- Die Maus-Zeichnung zeigt an jeder Taste ihre aktuelle Funktion („G6 · Sniper“), auf den Seiten Zuweisungen und DPI.
- Hinweise nennen die tatsächlich belegte Taste aus dem Profil, nicht die Werksbelegung.
- Erledigt in Phase 1: Tooltips auf allen Seiten, Erklärkasten Standard/Sniper, Tastenmarken mit Funktion, G-Shift-Hinweis.
- Offen: kurze Einführung beim ersten Start, Hervorhebung der Taste auf der Maus beim Überfahren eines Eintrags, „?“-Hilfe pro Seite.


### Phase 1 – Fundament (dieses Repo, jetzt)
1. Core: HID-Enumeration + overlapped I/O, HID++-Transport, Feature-Auflösung.
2. Core: Onboard-Codec (CRC, Profile, Directory, Bindings, LED-Blöcke) – 1:1-Port inkl. Read-modify-write.
3. Core: G502-Feature-API (DPI, Report-Rate, LEDs, Profile, Sektor-Read/Write mit Read-back).
4. Tests: CRC-Prüfwert `0x29B1`, Round-Trip echter c08b-Dumps, Binding-Encoding.
5. CLI: `info`, `features`, `dump`, `backup`, `restore`, `dpi`, `rate`, `led`, `profile`.
6. WPF-App: Shell (Topbar mit Profil-/DPI-Chip, Nav-Rail, Seitenpanel, Mausansicht, Statusleiste).
   Funktionsfähig: **Sensitivity**, **Lightsync (onboard + Live-Vorschau)**, **Profiles**, **Assignments**, **About**.
7. Sicherheit: Sitzungs-Backup, Lock, Konfliktwarnung G HUB / Dynamische Beleuchtung.

**Abnahme P1:** Mit angesteckter Maus zeigt die App Firmware, Profile und DPI an; DPI-Änderung,
Farbänderung und Tastenbelegung überleben ein Ab-/Anstecken und funktionieren ohne laufende App.

### Phase 2 – Komfort & Live-Effekte (umgesetzt)
Stand: Tray, Autostart, Einzelinstanz, DPI-/Profil-Popup (per Abfrage alle 0,4 s, da die Maus nicht jede Änderung meldet), Wiederverbinden, Live-Effekte (Bildschirm per GDI statt DXGI, Audio per NAudio-WASAPI-Loopback), Farbwähler, Profil-Export/-Import/-Kopie/-Reset, portable EXE. Sprachen Deutsch/Englisch (Einstellungen › Sprache, wirkt sofort) später nachgeholt.

- Hot-Plug, Tray, Autostart, DPI-OSD-Popup.
- Live-Engine (eigener Thread, 30–60 Hz, BUSY-Backoff): Screen-Sampler, Audio-Visualizer, Wave, DPI-Farben.
- Farbrad, gespeicherte Farben; Profil-Export/-Import, Kopieren, Reset; Lokalisierung DE/EN.
- Single-file-Release (`dotnet publish -r win-x64 --self-contained -p:PublishSingleFile=true`).

### Phase 3 – Makros & Software-Aktionen (umgesetzt)
Stand: Makro-Bibliothek (%APPDATA%\G502Hub\macros.json), Editor mit Aufnahme, Makros auf der Maus (freie Sektoren nach den Profilen, Sprünge über Sektorgrenzen, CRC), App-Makros über Button Spy + SendInput (Scancodes, Unicode-Text) mit Wiederholung Einmal / Solange gehalten / Ein/Aus / Halten umschalten.

- Makro-Editor (Aufnahme + Schrittliste), Onboard-Makro-Schreiber mit Sektor-Jumps.
- Button-Spy (0x8110) im Onboard-Modus als „Tap“: Toggle, App-Makros (Text tippen, Repeat) via `SendInput`.
- Tastatur-Layout-Beschriftung (`MapVirtualKeyEx`, `GetKeyNameText`).

### Phase 4 – Games & Apps (Regeln umgesetzt)
Stand: Regel-Engine (Programm, Spielordner, Fenstertitel; Vordergrund oder auch Hintergrund) → Profil-Slot und Beleuchtung; Spiele-Erkennung Steam/Epic/GOG; „Zuletzt benutzt“-Liste; Rückkehr zum vorherigen oder einem festen Profil. Dazu: Medien-Regeln, Cover-Farben (Regel-Beleuchtung und Live-Effekt), Installation für den eigenen Benutzer mit Deinstallation über Windows › Apps, Update-Prüfung und Release-Workflow über GitHub (dashibo/G502Hub). Bewusst weggelassen: CS2/Dota-2-GSI, LIGHTSYNC-Bridge, MSIX/winget.

- Regel-Engine: Vordergrund-App, Fenstertitel, laufende Spiele (Steam/Epic/GOG), Media-Session-Titel.
- Cover-Farben, CS2/Dota-2-GSI-Listener, optional LIGHTSYNC-Bridge-DLL.
- MSIX-Paket / winget-Manifest, Update-Check (opt-in).

## Risiken & offene Punkte

| Risiko | Gegenmaßnahme |
|---|---|
| G HUB / `logi_lamparray_service` / Windows „Dynamische Beleuchtung“ überschreiben LEDs/Profile | beim Start erkennen und warnen; Anleitung zum Abschalten (Einstellungen → Personalisierung → Dynamische Beleuchtung) |
| Welcher LED-Block die DPI-Leiste und welcher das Logo steuert, ist laut Quelle unbestätigt | einmal auf echter Hardware testen und in `LedZone` festhalten |
| Write-Fehler mitten im Sektor | Directory zuletzt; Read-back; Backup; Firmware fällt bei CRC-Fehler auf ROM zurück (kein Brick) |
| Framerate der Live-Effekte undokumentiert | drosseln, BUSY (0x08) auswerten |
| Host-Modus (0x8100 mode 2) ungeklärt | nicht verwenden; Software-Aktionen über Spy im Onboard-Modus |
