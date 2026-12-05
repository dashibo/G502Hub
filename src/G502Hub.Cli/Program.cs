using G502Hub.Core.Device;
using G502Hub.Core.Hidpp;
using G502Hub.Core.Onboard;
using G502Hub.Core.Services;

const string Usage = """
g502hub – G502 HERO auf der Kommandozeile

  info                      Gerät, Firmware, Live-DPI/Rate, LED-Zonen, Onboard-Layout
  features                  HID++-Feature-Tabelle
  profiles                  Profilverzeichnis und alle Nutzerprofile
  profile <slot>            Ein Profil im Detail (Tasten, LEDs, Name)
  dump <sektor>             Einen Sektor als Hex ausgeben (z.B. dump 0x0001)
  backup [datei]            Vollbackup des Mausspeichers (JSON)
  restore <datei> --yes     Backup zurückschreiben (nur geänderte Sektoren)
  init-profiles --yes       Werksprofile in die Nutzer-Slots kopieren (Backup vorher)
  reseal-rom <slot> --yes   Nutzer-Slot mit dem Werksprofil überschreiben und aktivieren
  raw <feature> <fn> [hex]  Diagnose: rohe HID++-Anfrage, z.B. raw 0x8070 7
  dpi <wert>                DPI sofort setzen (temporär, nur RAM)
  led <all|0|1> <#rrggbb>   Farbe sofort zeigen (temporär, nur RAM)
  led-release               Beleuchtung wieder der Maus/dem Profil überlassen
""";

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    Console.WriteLine(Usage);
    return 0;
}

Console.OutputEncoding = System.Text.Encoding.UTF8;

try
{
    using var dev = G502.Open();
    switch (args[0])
    {
        case "info": Info(dev); break;
        case "features":
            foreach (var f in dev.Features())
                Console.WriteLine($"{f.Index,3}  0x{f.Id:X4}  v{f.Version}  flags 0x{f.Flags:X2}");
            break;
        case "profiles": Profiles(dev); break;
        case "profile": ShowProfile(dev, (ushort)int.Parse(args[1])); break;
        case "dump":
            Console.WriteLine(Convert.ToHexString(dev.ReadSector(Convert.ToUInt16(args[1], args[1].StartsWith("0x") ? 16 : 10))));
            break;
        case "backup":
            Console.WriteLine("Backup gespeichert: " + BackupService.Save(BackupService.Dump(dev), args.ElementAtOrDefault(1)));
            break;
        case "restore":
            if (!args.Contains("--yes")) { Console.Error.WriteLine("Schreibt in die Maus. Mit --yes bestätigen."); return 2; }
            var written = BackupService.Restore(dev, BackupService.Load(args[1]));
            Console.WriteLine(written.Count == 0 ? "Nichts zu tun: Maus entspricht dem Backup."
                : "Wiederhergestellt: " + string.Join(", ", written.Select(s => $"0x{s:X4}")));
            break;
        case "init-profiles":
            if (!args.Contains("--yes")) { Console.Error.WriteLine("Schreibt in die Maus. Mit --yes bestätigen."); return 2; }
            Console.WriteLine("Backup: " + BackupService.Save(BackupService.Dump(dev)));
            dev.InitUserProfiles();
            Console.WriteLine($"Fertig. Aktiv: Sektor 0x{dev.GetCurrentProfile():X4}");
            break;
        case "reseal-rom":
        {
            if (!args.Contains("--yes")) { Console.Error.WriteLine("Schreibt in die Maus. Mit --yes bestätigen."); return 2; }
            var slot = ushort.Parse(args[1]);
            dev.WriteSector(slot, Crc16.Seal(dev.ReadSector((ushort)(G502.Rom + slot))));
            dev.SetCurrentProfile(slot);
            Console.WriteLine($"Slot {slot} = Werksprofil {slot}, aktiv: 0x{dev.GetCurrentProfile():X4}");
            break;
        }
        case "raw":
        {
            var fid = Convert.ToUInt16(args[1], 16);
            var idx = dev.Hidpp.FeatureIndex(fid) ?? throw new InvalidOperationException("Feature fehlt");
            var prm = args.Length > 3 ? Convert.FromHexString(args[3]) : [];
            Console.WriteLine(Convert.ToHexString(dev.Hidpp.Request(idx, byte.Parse(args[2]), prm)));
            break;
        }
        case "profile-dpi":
        {
            if (!args.Contains("--yes")) { Console.Error.WriteLine("Schreibt in die Maus. Mit --yes bestätigen."); return 2; }
            var sec = ushort.Parse(args[1]);
            var prof = dev.ReadProfile(sec);
            prof.Dpi[int.Parse(args[2]) - 1] = ushort.Parse(args[3]);
            dev.WriteProfile(sec, prof);
            Console.WriteLine("geschrieben und zurückgelesen: ok");
            break;
        }
        case "stress-save":
        {
            if (!args.Contains("--yes")) { Console.Error.WriteLine("Schreibt in die Maus. Mit --yes bestätigen."); return 2; }
            var cur = dev.GetCurrentProfile();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int n = 0; n < int.Parse(args[1]); n++)
            {
                var prof = dev.ReadProfile(cur);
                prof.Dpi[1] = (ushort)(n % 2 == 0 ? 1850 : 1800);
                var t0 = sw.ElapsedMilliseconds;
                dev.WriteProfile(cur, prof);
                var t1 = sw.ElapsedMilliseconds;
                dev.ReloadCurrentProfile(1);
                Console.WriteLine($"{n}: schreiben {t1 - t0} ms, neu laden {sw.ElapsedMilliseconds - t1} ms");
            }
            break;
        }
        case "bench":
        {
            foreach (var gap in args.Skip(2).Select(a => double.Parse(a, System.Globalization.CultureInfo.InvariantCulture)))
            {
                dev.Hidpp.GapMs = gap;
                int lostBefore = dev.Hidpp.LostReplies;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int n = int.Parse(args[1]);
                for (int i = 0; i < n; i++) dev.ReadSector((ushort)(G502.Rom + i % 6));
                Console.WriteLine($"Pause {gap,4} ms: {n * 16} Anfragen, {dev.Hidpp.LostReplies - lostBefore} ohne Antwort, {sw.ElapsedMilliseconds} ms");
            }
            break;
        }
        case "spy":
        {
            // Button spy for N seconds: prints which buttons are held. Ends with spy stop.
            string[] slots = ["L", "R", "M", "G4", "G5", "G6", "G7", "G8", "G9", "Tilt R", "Tilt L"];
            Console.WriteLine($"Tasten: {dev.SpyButtonCount()}, Zuordnung: {string.Join(" ", dev.SpyMapping())}");
            dev.ButtonMaskChanged += m =>
                Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  gehalten: {(m == 0 ? "–" : string.Join(" + ", Enumerable.Range(0, 11).Where(i => (m & (1 << i)) != 0).Select(i => slots[i])))}");
            dev.Hidpp.FeatureIndex(G502.ButtonSpy);
            dev.SpyStart();
            Console.WriteLine("Spy läuft …");
            Thread.Sleep(int.Parse(args.ElementAtOrDefault(1) ?? "10") * 1000);
            dev.SpyStop();
            Console.WriteLine("Spy beendet.");
            break;
        }
        case "left-click":
        {
            // Emergency: put left click back on the left button of a profile
            if (!args.Contains("--yes")) { Console.Error.WriteLine("Schreibt in die Maus. Mit --yes bestätigen."); return 2; }
            var sec = ushort.Parse(args[1]);
            var prof = dev.ReadProfile(sec);
            Console.WriteLine($"Vorher: {prof.Buttons[0].Describe()}");
            prof.Buttons[0] = MouseButtonBinding.Button(0);
            dev.WriteProfile(sec, prof);
            if (dev.GetCurrentProfile() == sec) dev.ReloadCurrentProfile();
            Console.WriteLine($"Nachher: {dev.ReadProfile(sec).Buttons[0].Describe()}");
            break;
        }
        case "reset-button":
        {
            // A button of a user profile back to the factory binding of the matching ROM profile
            if (!args.Contains("--yes")) { Console.Error.WriteLine("Schreibt in die Maus. Mit --yes bestätigen."); return 2; }
            var sec = ushort.Parse(args[1]);
            var prof = dev.ReadProfile(sec);
            var rom = dev.ReadProfile((ushort)(G502.Rom + sec));
            foreach (var slot in args.Skip(2).Where(a => a != "--yes").Select(int.Parse))
            {
                Console.WriteLine($"Taste {slot}: {prof.Buttons[slot].Describe()} -> {rom.Buttons[slot].Describe()}");
                prof.Buttons[slot] = rom.Buttons[slot];
            }
            dev.WriteProfile(sec, prof);
            if (dev.GetCurrentProfile() == sec) dev.ReloadCurrentProfile();
            break;
        }
        case "dpi":
            dev.SetDpi(int.Parse(args[1]));
            Console.WriteLine($"DPI jetzt {dev.GetDpi()} (temporär)");
            break;
        case "led":
            var color = Rgb.Parse(args[2]);
            dev.SetLedSoftwareControl(true);
            var zones = args[1] == "all" ? Enumerable.Range(0, dev.LedZones().Count) : [int.Parse(args[1])];
            foreach (var z in zones) dev.SetLed(z, LedEffect.Fixed(color));
            Console.WriteLine($"Farbe {color} gezeigt (RAM). Zurück mit: g502hub led-release");
            break;
        case "led-release":
            dev.SetLedSoftwareControl(false);
            dev.ReloadCurrentProfile();
            Console.WriteLine("Beleuchtung wieder vom Profil.");
            break;
        default:
            Console.Error.WriteLine($"Unbekannter Befehl '{args[0]}'.\n");
            Console.WriteLine(Usage);
            return 2;
    }
    return 0;
}
catch (DeviceNotFoundException e)
{
    Console.Error.WriteLine("G502 HERO nicht gefunden: " + e.Message);
    return 1;
}
catch (Exception e)
{
    Console.Error.WriteLine("Fehler: " + e.Message);
    return 1;
}

static void Info(G502 dev)
{
    var (maj, min) = dev.Hidpp.ProtocolVersion();
    Console.WriteLine($"Gerät:       {dev.Name()}  (HID++ {maj}.{min}, SW-ID 0x{dev.Hidpp.SwId:X})");
    foreach (var (type, version) in dev.Firmware())
        Console.WriteLine($"Firmware:    {version}  ({(type == 0 ? "App" : type == 1 ? "Bootloader" : $"Typ {type}")})");
    var info = dev.GetOnboardInfo();
    Console.WriteLine($"Onboard:     Format {info.ProfileFormat}, {info.ProfileCount} Profile, {info.RomProfileCount} ROM, " +
                      $"{info.ButtonCount} Tasten, {info.SectorCount} × {info.SectorSize} B, G-Shift {(info.HasGShift ? "ja" : "nein")}");
    Console.WriteLine($"Modus:       {(dev.GetMode() == G502.ModeOnboard ? "Onboard" : "Host")}");
    Console.WriteLine($"Profil:      Sektor 0x{dev.GetCurrentProfile():X4}, DPI-Stufe {dev.GetCurrentDpiIndex() + 1}");
    var (lo, hi, step) = dev.DpiRange();
    Console.WriteLine($"DPI:         {dev.GetDpi()} (Bereich {lo}–{hi}, Schritt {step})");
    Console.WriteLine($"Abfragerate: {1000 / dev.GetReportInterval()} Hz (möglich: {string.Join(", ", dev.ReportIntervals().Select(ms => 1000 / ms + " Hz"))})");
    foreach (var z in dev.LedZones())
        Console.WriteLine($"LED-Zone {z.Index}:  Ort {z.Location} ({z.Name}), Effekte {string.Join(", ", z.Effects.Select(e => $"0x{e.Key:X2}→{e.Value}"))}");
}

static void Profiles(G502 dev)
{
    var user = dev.UserDirectory();
    if (user is null) Console.WriteLine("Nutzerbereich leer: die Maus läuft mit ihren Werksprofilen (ROM).");
    var dir = user ?? dev.ReadDirectory();
    var current = dev.GetCurrentProfile();
    if (current >= G502.Rom) Console.WriteLine($"Aktiv: Werksprofil {current - G502.Rom} (ROM) – Nutzerprofile werden nicht verwendet.");
    foreach (var e in dir.Entries)
    {
        var p = dev.ReadProfile(e.Sector);
        if (!p.LooksValid)
        {
            Console.WriteLine($"{(e.Sector == current ? "*" : " ")} 0x{e.Sector:X4}  BESCHÄDIGT/ungültig – die Maus ignoriert diesen Sektor");
            continue;
        }
        var dpis = string.Join(" / ", p.DpiLevels().Select(l => l.Dpi));
        Console.WriteLine($"{(e.Sector == current ? "*" : " ")} 0x{e.Sector:X4}  {(e.Enabled ? "G9-Zyklus" : "         ")}  " +
                          $"{p.Name ?? "(Standardname)",-16} {p.ReportRateHz} Hz  {dpis} DPI  " +
                          $"LED {p.Leds[0].Describe()} | {p.Leds[1].Describe()}");
    }
}

static void ShowProfile(G502 dev, ushort sector)
{
    var p = dev.ReadProfile(sector);
    string[] names = ["Links", "Rechts", "Mitte", "G4 Zurück", "G5 Vor", "G6 Sniper", "G7", "G8", "G9", "Tilt rechts", "Tilt links"];
    Console.WriteLine($"Profil 0x{sector:X4}: {p.Name ?? "(Standardname)"}, CRC {(Crc16.IsValid(p.Raw) ? "ok" : "FALSCH")}");
    Console.WriteLine($"Rate {p.ReportRateHz} Hz, DPI {string.Join(" / ", p.Dpi)}, Standard-Stufe {p.DefaultDpiIndex + 1}, Sniper-Stufe {p.ShiftDpiIndex + 1}");
    for (int i = 0; i < names.Length; i++)
        Console.WriteLine($"  {names[i],-12} {p.Buttons[i].Describe(),-24} G-Shift: {p.GShift[i].Describe()}");
    Console.WriteLine($"  LED 0: {p.Leds[0].Describe()}   LED 1: {p.Leds[1].Describe()}");
}
