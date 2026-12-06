# G502 Hub für Windows 11 – Featureliste

Inoffizielle, schlanke G HUB-Alternative für die **Logitech G502 HERO (USB 046d:c08b)**.
Portierung von [Ahmedxsaad/g502-hub](https://github.com/Ahmedxsaad/g502-hub) (Linux, Python/Qt, GPL-3.0)
nach Windows 11 als native .NET-10/WPF-App. Kein Logitech-Dienst, kein Konto, keine Telemetrie,
keine Treiber – die App spricht HID++ 2.0 direkt mit der Maus (wie G HUB selbst).

Legende: **P1** = Phase 1 (Grundgerüst, in diesem Repo umgesetzt), **P2/P3/P4** = spätere Phasen
(siehe [ROADMAP.md](ROADMAP.md)). „Onboard“ = im Mausspeicher, funktioniert ohne App und an jedem PC.
„Live“ = von der App erzeugt, nur solange sie läuft (Tray).

## 1. Gerät & Verbindung

| Feature | Phase | Windows-Umsetzung |
|---|---|---|
| Maus automatisch finden (VID 046D / PID C08B, Interface 1, Usage-Page 0xFF00) | P1 | SetupAPI + `hid.dll` (P/Invoke), keine Fremdbibliothek |
| HID++ 2.0: Feature-Indizes zur Laufzeit auflösen, eigene SW-ID, BUSY/Timeout-Retry | P1 | `HidppTransport` mit überlapptem Lesen |
| Gerätename, Firmware (U1 / BL2), Feature-Tabelle anzeigen | P1 | About-Seite + CLI `info` |
| Hot-Plug: Ab-/Anstecken erkennen und neu verbinden | P2 | `WM_DEVICECHANGE` / `RegisterDeviceNotification` |
| Konflikterkennung: G HUB, Windows „Dynamische Beleuchtung“, OpenRGB laufen? | P1 (Warnung) | Prozessliste + LampArray-Hinweis |
| Exklusiv-Lock bei Mehrfach-Requests (App + CLI gleichzeitig) | P1 | Benannter Mutex `Global\G502Hub.Device` |

## 2. Sensitivity (DPI)

| Feature | Phase | Hinweis |
|---|---|---|
| Bis zu 5 DPI-Stufen, 100–25.600 in 50er-Schritten | P1 | onboard, im aktiven Profil |
| Default-Stufe und Sniper-Stufe (DPI-Shift, G6) | P1 | onboard |
| Ziehbarer DPI-Track; Maus folgt live beim Ziehen | P1 | 0x2201 setDpi (temporär) + Profil-Write beim Loslassen |
| Report-Rate 125 / 250 / 500 / 1000 Hz | P1 | onboard |
| Stufe hinzufügen / entfernen | P1 | |
| On-Screen-Popup „1600 DPI · Stufe 2/4“ bei G7/G8 | P2 | 0x8100-Event `currentDpiIndexChanged` → randloses Topmost-Fenster |
| Angle Snapping an/aus | P2 | Byte 17 im Profil |

## 3. Lightsync (Beleuchtung)

| Feature | Phase | Hinweis |
|---|---|---|
| Zonen: DPI-Leiste (Primary) und G-Logo, getrennt oder gemeinsam | P1 | 0x8070, 2 Zonen |
| **Onboard**-Effekte: Fest, Atmen (Periode, Helligkeit), Farbzyklus, Aus | P1 | LED-Blöcke im Profil |
| Farbrad + Hex/RGB-Felder + eigene Farbpalette | P1 (Hex/RGB/Presets), P2 (Rad) | |
| Live-Vorschau (RAM, persistence 0) ohne Flash-Write | P1 | `setZoneEffect(..., persistence=0)` |
| **Live: Screen-Sampler** – Farben folgen Bildschirm (ganz / Mitte / Kanten, je Zone) | P2 | DXGI Desktop Duplication (Windows.Graphics.Capture als Fallback), ~30 Hz |
| **Live: Audio-Visualizer** – Pulse / Spektrum / Rainbow-Beats | P2 | WASAPI-Loopback + FFT |
| **Live: Farbwelle** DPI-Leiste → Logo | P2 | |
| **Live: DPI-Farben** – Farbe zeigt aktuelle DPI-Stufe | P2 | |
| Beim Beenden: gespeicherte Onboard-Beleuchtung kommt zurück | P2 | `setSwControl(0,0)` |

## 4. Assignments (Tastenbelegung)

| Feature | Phase | Hinweis |
|---|---|---|
| Alle 11 Tasten (L, R, M, G4, G5, G6, G7, G8, G9, Tilt L/R) | P1 | onboard |
| Zwei Ebenen: Primär + G-Shift | P1 | Tabelle +32 und +96 im Profil |
| Mausaktionen, Scrollen, DPI-/Profil-Steuerung | P1 | |
| Tastenkombination (Strg/Shift/Alt/Win + Taste), beschriftet nach Layout (QWERTZ, AZERTY, …) | P1 (Aufnahme), P2 (Layout-Labels via `MapVirtualKeyEx`) | |
| Medientasten (Play/Pause, Lautstärke, Weiter, …) | P1 | HID Consumer-Page |
| Taste deaktivieren / Werkseinstellung | P1 | `80 00 FF FF` (nicht libratbags `00…`-Bug) |
| **Toggle** (einmal drücken = halten, nochmal = loslassen) | P3 | App-seitig: 0x8110 Button-Spy + `SendInput` |

## 5. Macros

| Feature | Phase | Hinweis |
|---|---|---|
| Makros aufnehmen (Tastatur) oder Schritt für Schritt bauen | P3 | Schritte: Taste, Text, Warten, Klick, Scroll, Medientaste |
| Haltedauer je Taste/Klick | P3 | |
| **Onboard** speichern (Makro-Format 1, Sektoren nach den Profilen, Jumps über Sektorgrenzen) | P3 | |
| **App-Makros**: Text im Tastaturlayout tippen, wiederholen solange gedrückt, Toggle | P3 | `SendInput` mit `KEYEVENTF_UNICODE` |

## 6. Profiles

| Feature | Phase | Hinweis |
|---|---|---|
| 5 Onboard-Slots: anzeigen, aktivieren, umbenennen | P1 | |
| In G9-Zyklus aufnehmen / ausschließen | P1 | Directory-Sektor 0 |
| Erstinitialisierung (Werksprofile → Nutzerbereich kopieren), falls nie eingerichtet | P1 | wie G HUB beim ersten Start |
| Slot kopieren, auf Werkseinstellung zurücksetzen | P2 | |
| Profil als Datei exportieren / importieren (`.g502profile`, JSON + Rohsektor) | P2 | |
| **Vollbackup** des Mausspeichers vor der ersten Änderung jeder Sitzung | P1 | `%LOCALAPPDATA%\G502Hub\backups\` |
| Backup wiederherstellen, Backup-Ordner öffnen | P1 (CLI + Button) | |

## 7. Games & Apps (Regeln)

| Feature | Phase | Windows-Umsetzung |
|---|---|---|
| Regeln „Wenn … dann …“ (Profil-Slot, Beleuchtung/Live-Effekt), Priorität per Reihenfolge, Rückkehr zum vorherigen oder festen Profil | P4 ✅ | Abfrage des Vordergrundfensters alle 0,5 s |
| Auslöser: Spiel läuft (Steam, Epic, GOG automatisch erkannt) | P4 ✅ | Steam `libraryfolders.vdf` + `appmanifest_*.acf`, Epic-Manifeste, GOG-Registry; Regel gilt für jedes Programm im Spielordner, optional auch im Hintergrund |
| Auslöser: App im Vordergrund / Fenstertitel enthält … | P4 ✅ | `GetForegroundWindow` + `QueryFullProcessImageName` |
| Auslöser: laufende Medien enthalten … (YouTube, Spotify, VLC, …) | P4 ✅ | `GlobalSystemMediaTransportControlsSessionManager` (WinRT) |
| Farben aus dem Spiel-Cover (Steam-Artwork), Album-/Video-Cover, Programmsymbol | P4 ✅ | Steam `appcache\librarycache`, Medien-Thumbnail; Farbwahl nach Farbton-Histogramm |
| **Game-driven Lighting**: CS2 / Dota 2 via Game State Integration (Leben, Bombe, Flash, Mana) | P4 | lokaler HTTP-Listener 127.0.0.1, GSI-cfg per Klick |
| LIGHTSYNC-SDK-Spiele (eigene `LogitechLed.dll`-Bridge) | P4 (optional) | unter Windows ohne Proton-Umweg möglich |

## 8. App / System

| Feature | Phase | Hinweis |
|---|---|---|
| Dunkles UI im G HUB-Stil, Win11-Mica-Titelleiste | P1 | WPF, eigene Styles, keine UI-Bibliothek |
| Tray-Icon, Minimieren in den Tray, Autostart mit Windows | P2 | `HKCU\...\Run` |
| CLI `g502hub` (info, dump, backup, restore, dpi, led, profile) | P1 | für Skripte & Debugging |
| Sprachen: Deutsch, Englisch, umschaltbar ohne Neustart | P2 ✅ | Deutsch ist Quelltext, `Core/Localization/en.json`; Test prüft, dass jeder Text übersetzt ist |
| Portable EXE (single-file, self-contained) + MSIX/Winget | P2 / P4 | |
| Keine Netzwerkzugriffe (Ausnahme optional: Update-Check) | P1 | |
| Maus-Illustration selbst gezeichnet (kein Logitech-Produktfoto im Paket) | P1 | Vektor in XAML, Zonen leuchten mit |

## 9. Sicherheit (übernommen vom Linux-Projekt)

- Vor der ersten Änderung je Sitzung: Vollbackup aller 16 Sektoren.
- Nur Nutzerbereich (Sektoren < `sector_count`, niemals ROM `0x01xx`), Directory immer zuletzt.
- Jeder Write wird zurückgelesen und verglichen; CRC-16/CCITT-FALSE.
- Read-modify-write: unbekannte Bytes bleiben unverändert (G-Shift-Tabelle, Reserve-Bytes, `90 xx FF FF`-Tails).
- Keine versteckten/Engineering-Features (0x00C2 DFU, 0x18xx, 0x1Exx) – nie.
- Live-Effekte nur im RAM: Beenden stellt die gespeicherte Beleuchtung wieder her.
