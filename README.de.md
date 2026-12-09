# G502 Hub für Windows 11

[English](README.md) · **Deutsch**

Inoffizielle, schlanke G HUB-Alternative für die **Logitech G502 HERO (USB 046d:c08b)** –
Windows-Port von [Ahmedxsaad/g502-hub](https://github.com/Ahmedxsaad/g502-hub) (Linux).
Native .NET-10/WPF-App, spricht HID++ 2.0 direkt mit der Maus. Keine Logitech-Dienste,
kein Konto, keine Telemetrie, keine Treiber, kein Admin.

[![Unterstütze mich auf Ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/devnull53891)

**Download:** [neuestes Release](https://github.com/dashibo/G502Hub/releases/latest)
- `G502Hub-Setup.exe` – Installer: Ordner wählen, Startmenü-Eintrag, auf Wunsch Desktop-Verknüpfung und Autostart. Ohne Admin-Rechte. Erneut ausführen aktualisiert: Er erkennt die installierte Version, beendet ein laufendes G502 Hub und startet es danach wieder.
- `G502Hub.exe` – portabel, eine Datei, läuft von überall; installiert sich auf Wunsch selbst (Einstellungen › Installation).

- Featureliste: [docs/FEATURES.md](docs/FEATURES.md)
- Programmierplan: [docs/ROADMAP.md](docs/ROADMAP.md)
- UI-Design (klickbar): https://claude.ai/artifact/Hc8qVJHwuusZzrrinwKz8L · Quellen in [design/canvas](design/canvas)

## Stand (Phase 1)

| Bereich | Status |
|---|---|
| HID++-Transport über Windows-HID (P/Invoke, keine Abhängigkeiten) | ✅ auf echter Maus getestet (FW U1 74.00.B0005) |
| Onboard-Codec: Profile, Verzeichnis, Tasten, LEDs, Makros, CRC | ✅ Unit-Tests, byte-genaue Round-Trips echter Dumps |
| Protokoll gegen simulierte Maus (doppelte Antworten, verworfene Anfragen, Blockzähler) | ✅ 9 Tests, erkennen alle bisher gefundenen Fehler |
| Hardware-Tests (Lesen, Profilwechsel, Speichern wie die App) | ✅ gegen echte Maus, nur mit `G502HUB_HARDWARE=1` |
| CLI `g502hub` | ✅ info, features, profiles, profile, dump, backup, restore, dpi, led |
| App: Lightsync (onboard + Live-Vorschau), DPI, Zuweisungen (2 Ebenen), Profile, Backups, Info | ✅ gebaut, Lesen getestet · Schreiben noch nicht auf Hardware getestet |
| **Phase 2:** Infobereich (Tray), Autostart, Einzelinstanz, `--exit` | ✅ getestet per UI-Automatisierung |
| **Phase 2:** DPI-/Profil-Popup, automatisches Wiederverbinden | ✅ Popup getestet (DPI-Wechsel von außen); Abstecken/Anstecken noch nicht |
| **Phase 2:** Live-Effekte Bildschirm, Audio, Farbwelle, DPI-Farben | ✅ senden LED-Bilder an die Maus (gemessen) |
| **Phase 2:** Farbwähler + eigene Farben, Profil exportieren/importieren/kopieren/zurücksetzen | ✅ gebaut · noch nicht per Klick getestet |
| **Phase 2:** portable EXE (`dist\G502Hub.exe`, ohne .NET-Installation) | ✅ startet und verbindet |
| **Phase 3:** Makro-Editor (bauen, aufnehmen), Makros auf der Maus (Sektoren 6–15, mit Sprüngen), App-Makros (Text in jedem Layout, solange gehalten, Ein/Aus, Halten umschalten) | ✅ Schreiben/Lesen auf der Maus getestet · Zuweisen und Auslösen noch nicht von Hand getestet |
| Taste leuchtet auf der Zeichnung, solange sie gedrückt ist (Button Spy) | ✅ |
| **Phase 4:** Regeln für Spiele & Apps – Programm, Spielordner (Steam/Epic/GOG erkannt) oder Fenstertitel → Profil und Beleuchtung, Rückkehr zum vorherigen Profil | ✅ Profilwechsel 1 → 2 → 1 per UI-Automatisierung an der Maus getestet |
| **Phase 4:** Medien-Regeln (Spotify, YouTube, … – Titel, Künstler oder App) | ✅ mit laufender Firefox-Musik getestet |
| **Phase 4:** Cover-Farben (Steam-Bild, Album-/Video-Cover, Programmsymbol) als Regel-Beleuchtung und als Live-Effekt | ✅ Steam-Bild und Album-Cover getestet |
| **Phase 4:** Installieren für den eigenen Benutzer (ohne Admin), Deinstallieren über Windows-Einstellungen › Apps | ✅ Installieren und Deinstallieren getestet |
| **Phase 4:** Update-Prüfung über GitHub-Releases (abschaltbar, aus bis zum Einschalten), Update mit SHA-256-Prüfung | ✅ gebaut · braucht das erste Release zum Testen |
| Sprachen Deutsch/Englisch, umschaltbar unter Einstellungen › Sprache (sofort, ohne Neustart) | ✅ |
| CS2/Dota-2-Beleuchtung (GSI) | ⏳ nicht geplant |

## Bauen & starten

```powershell
dotnet build G502Hub.slnx
dotnet test tests/G502Hub.Core.Tests
```

Hardware-Tests (schreiben in die Maus, App vorher schließen):

```powershell
$env:G502HUB_HARDWARE=1; dotnet test tests/G502Hub.Core.Tests --filter HardwareTests
```

```powershell
dotnet run --project src/G502Hub.App
```

CLI:

```powershell
dotnet run --project src/G502Hub.Cli -- info
```

Portable EXE (eine Datei, ohne .NET-Installation):

```powershell
dotnet publish src/G502Hub.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist
```

Kommandozeile der App: `--tray` (versteckt im Infobereich starten, nutzt der Autostart), `--exit` (laufende Instanz sauber beenden), `--page <seite>` (mit einer Seite starten, z. B. `games`, `settings`), `--uninstall` (installierte Kopie entfernen).

## Installieren

**Setup:** `G502Hub-Setup.exe` installiert nur für dich (ohne Admin-Rechte), standardmäßig nach
`%LOCALAPPDATA%\Programs\G502Hub`; jeder Ordner, in den du schreiben darfst, geht (nicht *Program Files*:
dort aktualisiert sich die App selbst). Ein neueres Setup aktualisiert die installierte Kopie an Ort und Stelle.
Beim Deinstallieren werden nur die eigenen Dateien der App aus ihrem Ordner entfernt.

**Mit Windows starten** ist eine Aufgabe in der Aufgabenplanung („G502Hub Autostart (*Benutzer*)“): Sie startet
die App 5 Sekunden nach dem Anmelden, ohne Admin-Rechte, auch im Akkubetrieb. Bis 0.5.1 war es ein Eintrag unter
`HKCU\…\Run`, den Windows auf manchen PCs beim Anmelden übersprungen hat; so ein Eintrag wird beim nächsten
App-Start bzw. beim Update durch das Setup auf die Aufgabe umgestellt.

**Portabel:** Die EXE läuft von überall. Unter **Einstellungen › Installation › Installieren** kopiert sie sich nach `%LOCALAPPDATA%\Programs\G502Hub` (nur für dich, ohne Admin-Rechte), legt einen Startmenü-Eintrag an und erscheint unter Windows-Einstellungen › Apps, wo man sie auch wieder entfernt. Einstellungen, Regeln, Makros und Backups liegen in `%APPDATA%\G502Hub`; beim Deinstallieren wird gefragt, ob sie bleiben.

## Release auf GitHub

Repository: https://github.com/dashibo/G502Hub. Ein Versions-Tag baut und veröffentlicht die EXE automatisch (`.github/workflows/release.yml`):

```powershell
git tag v0.4.0
```

```powershell
git push origin v0.4.0
```

Das Release enthält `G502Hub-Setup.exe` (Inno Setup, [`installer/G502Hub.iss`](installer/G502Hub.iss)), `G502Hub.exe` und `G502Hub.exe.sha256`. Von Hand gestartet baut der Workflow einen Test-Build (Artefakt, kein Release). Die Update-Prüfung der App (Einstellungen › Updates) fragt `releases/latest` dieses Repos ab und ersetzt die EXE nur, wenn die Prüfsumme stimmt. Die Version kommt aus dem Tag; lokal steht sie in `Directory.Build.props`.

Abhängigkeit: [NAudio](https://github.com/naudio/NAudio) (MIT) für den Audio-Visualizer; Paketquelle steht in `nuget.config`.

## Projektstruktur

```
src/G502Hub.Core   HID (Win32), HID++-Transport, G502-Features, Onboard-Codec, Backups, DeviceSession
src/G502Hub.Cli    Kommandozeile g502hub
src/G502Hub.App    WPF-Oberfläche (MVVM ohne Framework)
tests/             xUnit, Fixtures = echte c08b-Speicherabbilder
docs/              Featureliste, Programmierplan
design/            UI-Design-Canvas, Screenshots der App
```

## Sicherheit

- Vor der ersten Änderung jeder Sitzung: Vollbackup nach `%LOCALAPPDATA%\G502Hub\backups\`
  (gleiches JSON-Format wie die Linux-Version).
- Nur Nutzersektoren, nie ROM; Verzeichnis zuletzt; jeder Write wird zurückgelesen.
- Read-modify-write: unbekannte Bytes bleiben erhalten.
- Live-Vorschau nur im RAM der Maus; „Speichern“ schreibt erst in den Flash.

## Hinweise

- **G HUB-Reste:** `logi_lamparray_service` und Windows „Dynamische Beleuchtung“ können
  parallel auf die Maus zugreifen. Die App warnt, wenn sie laufen.
- Debug-Trace aller HID++-Pakete: `G502HUB_TRACE=1` (CLI, stderr) oder `G502HUB_TRACE_FILE=<datei>` (auch für die App).
- Eigenheiten der Maus (FW U1 74.00), die der Code berücksichtigt: Antworten kommen manchmal doppelt; `setCurrentProfile` und `memoryWriteEnd` werden ~30 ms später ein zweites Mal beantwortet, Anfragen dazwischen verwirft die Maus; `memoryWrite` meldet einen Blockzähler; im Onboard-Modus lehnt sie `setReportRate` ab.

## Unterstützen

G502 Hub ist kostenlos. Wer die Entwicklung unterstützen möchte: [ko-fi.com/devnull53891](https://ko-fi.com/devnull53891) – der Knopf steht auch in der App unter **INFO**.

## Lizenz

GPL-3.0 (abgeleitet von g502-hub). Die Maus in der App ist eine eigene Vektorzeichnung;
es wird kein Logitech-Foto oder -Logo mitgeliefert. Logitech, G502 und G HUB sind Marken von Logitech.
