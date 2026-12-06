using G502Hub.Core.Hidpp;
using G502Hub.Core.Onboard;

namespace G502Hub.Core.Device;

public sealed record OnboardInfo(
    int MemoryModel, int ProfileFormat, int MacroFormat, int ProfileCount, int RomProfileCount,
    int ButtonCount, int SectorCount, int SectorSize, int MechanicalLayout, int VariousInfo)
{
    public bool HasGShift => (MechanicalLayout & 0x03) == 2;
    public bool HasDpiShift => ((MechanicalLayout & 0x0C) >> 2) == 2;
}

public sealed record LedZone(int Index, int Location, IReadOnlyDictionary<int, int> Effects)
{
    /// <summary>Effect id -> effect index in this zone (setZoneEffect takes the index).</summary>
    public string Name => Location switch { 1 => L("DPI-Leiste"), 2 => L("Logo"), _ => L("Zone {0}", Location) };
}

public sealed class WriteDesyncException(string message) : IOException(message);

public sealed record FeatureEntry(int Index, ushort Id, byte Flags, byte Version);

/// <summary>
/// The G502 HERO's HID++ features: onboard profiles, DPI, report rate, LEDs, button spy.
/// All methods are synchronous; multi-request sequences run under a cross-process lock.
/// </summary>
public sealed class G502 : IDisposable
{
    public const ushort Vid = 0x046D, Pid = 0xC08B;
    public const ushort Root = 0x0000, FeatureSet = 0x0001, FwVersion = 0x0003, DeviceName = 0x0005;
    public const ushort AdjustableDpi = 0x2201, ReportRate = 0x8060;
    public const ushort ColorLedEffects = 0x8070, OnboardProfiles = 0x8100, ButtonSpy = 0x8110;
    public const int ModeOnboard = 1, ModeHost = 2;
    public const ushort Rom = 0x0100;

    private OnboardInfo? _onboardInfo;
    private List<LedZone>? _zones;

    public HidppTransport Hidpp { get; }

    /// <summary>Raised on a HID thread when the mouse reports a profile change (sector).</summary>
    public event Action<ushort>? ProfileChanged;
    /// <summary>Raised on a HID thread when the mouse reports a DPI level change (index).</summary>
    public event Action<int>? DpiIndexChanged;
    /// <summary>Raised on a HID thread with the pressed-button mask while the spy runs.</summary>
    public event Action<ushort>? ButtonMaskChanged;
    public event Action<Exception>? Disconnected;

    public G502(HidppTransport transport)
    {
        Hidpp = transport;
        Hidpp.EventReceived += OnEvent;
        Hidpp.Disconnected += e => Disconnected?.Invoke(e);
    }

    public static G502 Open() => new(HidppTransport.Open(Vid, Pid));

    public void Dispose() => Hidpp.Dispose();

    private void OnEvent(HidppEvent ev)
    {
        try
        {
            if (ev.FeatureIndex == Hidpp.CachedFeatureIndex(OnboardProfiles))
            {
                if (ev.EventId == 0) ProfileChanged?.Invoke((ushort)(ev.Params[0] << 8 | ev.Params[1]));
                else if (ev.EventId == 1) DpiIndexChanged?.Invoke(ev.Params[0]);
            }
            else if (ev.FeatureIndex == Hidpp.CachedFeatureIndex(ButtonSpy) && ev.EventId == 0)
            {
                ButtonMaskChanged?.Invoke((ushort)(ev.Params[0] << 8 | ev.Params[1]));
            }
        }
        catch (Exception)
        {
            // Feature lookups are cached after the first request; an event before that is dropped
        }
    }

    private byte[] Call(ushort featureId, byte function, ReadOnlySpan<byte> parameters = default, int retries = 5, int timeoutMs = 40, int echoMs = 0, bool resend = true)
    {
        var idx = Hidpp.FeatureIndex(featureId) ?? throw new HidppException(HidppException.Unsupported, featureId, function);
        return Hidpp.Request(idx, function, parameters, timeoutMs, retries, echoMs, resend);
    }

    private static byte[] Be16(int v) => [(byte)(v >> 8), (byte)v];

    // ------------------------------------------------------------ identity

    public IReadOnlyList<FeatureEntry> Features()
    {
        int count = Call(FeatureSet, 0)[0];
        var list = new List<FeatureEntry> { new(0, Root, 0, 0) };
        for (int i = 1; i <= count; i++)
        {
            var r = Call(FeatureSet, 1, [(byte)i]);
            list.Add(new FeatureEntry(i, (ushort)(r[0] << 8 | r[1]), r[2], r[3]));
        }
        return list;
    }

    public string Name()
    {
        int length = Call(DeviceName, 0)[0];
        var bytes = new List<byte>();
        while (bytes.Count < length) bytes.AddRange(Call(DeviceName, 1, [(byte)bytes.Count]));
        return System.Text.Encoding.ASCII.GetString(bytes.Take(length).ToArray());
    }

    /// <summary>(type, "U1 69.00.B0009") per firmware entity. Type 0 = app, 1 = bootloader.</summary>
    public IReadOnlyList<(int Type, string Version)> Firmware()
    {
        var list = new List<(int, string)>();
        int n = Call(FwVersion, 0)[0];
        for (int e = 0; e < n; e++)
        {
            var r = Call(FwVersion, 1, [(byte)e]);
            var prefix = System.Text.Encoding.ASCII.GetString(r, 1, 3).Trim('\0', ' ');
            list.Add((r[0] & 0x0F, $"{prefix} {r[4]:X2}.{r[5]:X2}.B{(r[6] << 8 | r[7]):X4}"));
        }
        return list;
    }

    // ------------------------------------------------------------ onboard profiles

    public OnboardInfo GetOnboardInfo()
    {
        if (_onboardInfo is null)
        {
            var r = Call(OnboardProfiles, 0);
            _onboardInfo = new OnboardInfo(r[0], r[1], r[2], r[3], r[4], r[5], r[6], r[7] << 8 | r[8], r[9], r[10]);
        }
        return _onboardInfo;
    }

    public int GetMode() => Call(OnboardProfiles, 2)[0];

    public void SetMode(int mode)
    {
        if (mode is not (ModeOnboard or ModeHost)) throw new ArgumentOutOfRangeException(nameof(mode));
        Call(OnboardProfiles, 1, [(byte)mode]);
    }

    /// <summary>The active profile's sector, e.g. 0x0002 for user profile 2.</summary>
    public ushort GetCurrentProfile()
    {
        var r = Call(OnboardProfiles, 4);
        return (ushort)(r[0] << 8 | r[1]);
    }

    public void SetCurrentProfile(ushort sector) => Call(OnboardProfiles, 3, Be16(sector), echoMs: 50);

    public int GetCurrentDpiIndex() => Call(OnboardProfiles, 11)[0];

    /// <summary>Active profile and DPI level in one quick look, for polling: one retry only, so a
    /// busy mouse costs little; the next poll follows anyway.</summary>
    public (ushort Profile, int DpiIndex) PollState()
    {
        var p = Call(OnboardProfiles, 4, retries: 1);
        var d = Call(OnboardProfiles, 11, retries: 1);
        return ((ushort)(p[0] << 8 | p[1]), d[0]);
    }

    public void SetCurrentDpiIndex(int index)
    {
        if (index is < 0 or > 4) throw new ArgumentOutOfRangeException(nameof(index), "0-4");
        Call(OnboardProfiles, 12, [(byte)index]);
    }

    /// <summary>
    /// Make the firmware re-read the active profile after it was rewritten: hop to another
    /// enabled slot and back, or (with none) leave host mode. Then restore the DPI level.
    /// </summary>
    public void ReloadCurrentProfile(int? dpiIndex = null, ushort? otherSector = null, int? levelCount = null)
    {
        using var _ = DeviceLock.Acquire();
        var current = GetCurrentProfile();
        int level = dpiIndex ?? GetCurrentDpiIndex();
        var other = otherSector ?? ReadDirectory().Entries.Where(e => e.Sector != current && e.Enabled)
            .Select(e => (ushort?)e.Sector).FirstOrDefault();
        if (other is ushort o)
        {
            SetCurrentProfile(o);
            SetCurrentProfile(current);
        }
        else
        {
            SetMode(ModeHost);
            SetMode(ModeOnboard);
        }
        if (level < (levelCount ?? ReadProfile(current).DpiLevels().Count)) SetCurrentDpiIndex(level);
    }

    /// <summary>
    /// Read a whole sector in 16-byte chunks. With verify the sector is read until two reads
    /// agree, for data that must be right (backups, read-back after a write).
    /// </summary>
    public byte[] ReadSector(ushort sector, bool verify = false)
    {
        using var _ = DeviceLock.Acquire();
        var data = ReadSectorOnce(sector);
        if (!verify) return data;
        for (int i = 0; i < 4; i++)
        {
            var again = ReadSectorOnce(sector);
            if (again.AsSpan().SequenceEqual(data)) return data;
            data = again;
        }
        throw new IOException(L("Sektor 0x{0:X4} lässt sich nicht stabil lesen", sector));
    }

    private byte[] ReadSectorOnce(ushort sector)
    {
        int size = GetOnboardInfo().SectorSize;
        var data = new byte[size];
        for (int off = 0; off < size; off += 16)
        {
            int start = Math.Min(off, size - 16); // the firmware rejects offsets past size-16
            var r = Call(OnboardProfiles, 5, [.. Be16(sector), .. Be16(start)], retries: 6);
            r.AsSpan(0, 16).CopyTo(data.AsSpan(start));
        }
        return data;
    }

    /// <summary>
    /// Write a full sector and verify it by reading it back. Refuses ROM and out-of-range
    /// sectors, and (unless allowBadCrc) a sector whose CRC does not match. A failed attempt
    /// is repeated from the start of the sector, never chunk by chunk: a repeated chunk would
    /// shift the rest of the sector by 16 bytes. memoryWriteEnd, which is what commits the
    /// sector to flash, is only sent once every chunk of the transfer was acknowledged.
    /// </summary>
    public void WriteSector(ushort sector, byte[] data, bool allowBadCrc = false)
    {
        using var _ = DeviceLock.Acquire();
        var info = GetOnboardInfo();
        if (sector >= Rom || sector >= info.SectorCount) throw new ArgumentException(L("Sektor 0x{0:X4} ist nicht beschreibbar", sector));
        if (data.Length != info.SectorSize) throw new ArgumentException(L("Sektor muss {0} Bytes lang sein", info.SectorSize));
        bool sealedOk = Crc16.IsValid(data);
        if (!sealedOk && !allowBadCrc) throw new InvalidOperationException(L("Sektor mit falscher CRC wird nicht geschrieben"));
        int differing = 0;
        const int attempts = 6;
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            try
            {
                WriteOnce(sector, data, sealedOk);
                WaitForCommit();
                var back = ReadSector(sector);
                if (back.AsSpan().SequenceEqual(data)) return;
                back = ReadSector(sector, verify: true); // a mismatch is confirmed before retrying
                if (back.AsSpan().SequenceEqual(data)) return;
                differing = back.Zip(data).Count(p => p.First != p.Second);
            }
            // A lost request, a chunk counter that does not match, "busy", or "invalid argument"
            // (the mouse no longer sees the transfer as open) all mean: start the sector over
            catch (Exception e) when (attempt < attempts - 1 && (e is TimeoutException || e is WriteDesyncException
                || e is HidppException { Code: HidppException.Busy or HidppException.InvalidArgument }))
            {
                // Never "close" a broken transfer with memoryWriteEnd: the mouse keeps its write
                // buffer between transfers and would commit old and new chunks mixed. A transfer
                // without memoryWriteEnd leaves the flash untouched; the retry opens a new one.
            }
            Thread.Sleep(200 * (attempt + 1)); // spread the attempts over a burst of lost requests
        }
        throw new IOException(L("Rücklesen von Sektor 0x{0:X4} stimmt nach {1} Versuchen nicht ({2} Bytes abweichend)", sector, attempts, differing));
    }

    private void WriteOnce(ushort sector, byte[] data, bool sealedOk)
    {
        // memoryAddrWrite only (re)opens the transfer, so sending it again is harmless
        Call(OnboardProfiles, 6, [.. Be16(sector), 0, 0, .. Be16(data.Length)]);
        int chunks = 0;
        for (int off = 0; off < data.Length; off += 16)
        {
            var chunk = new byte[16];
            Array.Fill(chunk, (byte)0xFF);
            data.AsSpan(off, Math.Min(16, data.Length - off)).CopyTo(chunk);
            // A chunk is never sent twice (the mouse would take it twice). Without an answer the
            // transport pings instead, which releases an answer the mouse is holding back; the
            // chunk counter below catches anything that still went wrong.
            var r = Call(OnboardProfiles, 7, chunk, resend: false);
            chunks++;
            int count = r[0] << 8 | r[1];
            if (count != 0 && count != chunks)
                throw new WriteDesyncException(L("Maus meldet Block {0}, gesendet {1}", count, chunks));
        }
        try
        {
            // Committing the same buffer twice is harmless; the flash commit can take ~250 ms
            Call(OnboardProfiles, 8, retries: 2, timeoutMs: 600, echoMs: 50);
        }
        catch (HidppException e) when (e.Code == HidppException.HardwareError && !sealedOk)
        {
            // Expected for an unsealed sector: stored, then ignored by the firmware
        }
    }

    /// <summary>
    /// After memoryWriteEnd the mouse keeps writing its flash for a while. Requests sent in that
    /// time get lost, answered late or even arrive twice (measured on FW U1 74.00), so it gets a
    /// quiet moment first and must then answer again.
    /// </summary>
    private void WaitForCommit()
    {
        Thread.Sleep(200);
        // one request with retries: an answer to an earlier attempt also counts
        Call(OnboardProfiles, 2, timeoutMs: 100, retries: 10);
    }

    /// <summary>The user directory, or null while the mouse still runs its factory profiles.</summary>
    public ProfileDirectory? UserDirectory() => ProfileDirectory.Decode(ReadSector(0x0000));

    /// <summary>The user directory, or the ROM one if the user one was never written.</summary>
    public ProfileDirectory ReadDirectory() =>
        UserDirectory() ?? ProfileDirectory.Decode(ReadSector(Rom)) ?? throw new InvalidDataException(L("kein Profilverzeichnis"));

    public void WriteDirectory(ProfileDirectory dir) => WriteSector(0x0000, dir.Encode(GetOnboardInfo().SectorSize));

    /// <summary>
    /// Copy the factory profiles into the user area, as G HUB does on first use.
    /// The directory is written last, so a failure leaves the mouse on its ROM profiles.
    /// </summary>
    public void InitUserProfiles()
    {
        using var _ = DeviceLock.Acquire();
        var info = GetOnboardInfo();
        var rom = (ProfileDirectory.Decode(ReadSector(Rom)) ?? throw new InvalidDataException(L("kein ROM-Verzeichnis")))
            .Entries.Take(info.ProfileCount).ToList();
        for (int n = 1; n <= rom.Count; n++) WriteSector((ushort)n, Crc16.Seal(ReadSector(rom[n - 1].Sector)));
        var entries = rom.Select((e, i) => new DirEntry((ushort)(i + 1), e.Enabled)).ToList();
        WriteSector(0x0000, new ProfileDirectory(entries).Encode(info.SectorSize));
        var current = GetCurrentProfile();
        for (int n = 1; n <= rom.Count; n++)
            if (rom[n - 1].Sector == current) SetCurrentProfile((ushort)n);
    }

    public Profile ReadProfile(ushort sector) => Profile.Decode(ReadSector(sector));

    // ------------------------------------------------------------ macros

    /// <summary>
    /// Flash sectors free for macros: past the directory and the profiles, not referenced by any
    /// macro binding of the given profiles. Sectors are listed in ascending order.
    /// </summary>
    public List<ushort> FreeMacroSectors(IEnumerable<Profile> profiles)
    {
        var info = GetOnboardInfo();
        var used = MacroLayout.SectorsInUse(profiles, s => ReadSector(s));
        return Enumerable.Range(info.ProfileCount + 1, info.SectorCount - info.ProfileCount - 1)
            .Select(i => (ushort)i).Where(s => !used.Contains(s)).ToList();
    }

    /// <summary>Write a macro into the given free sectors; returns the binding that runs it.</summary>
    public MacroBinding WriteMacro(IEnumerable<MacroStep> steps, IReadOnlyList<ushort> freeSectors)
    {
        using var _ = DeviceLock.Acquire();
        var layout = MacroLayout.Build(steps, freeSectors, GetOnboardInfo().SectorSize);
        foreach (var (sector, data) in layout) WriteSector(sector, data);
        return new MacroBinding((byte)layout[0].Sector, 0);
    }

    public List<MacroStep> ReadMacro(MacroBinding binding) => MacroCodec.Decode(s => ReadSector((ushort)s), binding.Page, binding.Offset);

    public void WriteProfile(ushort sector, Profile profile) => WriteSector(sector, profile.Encode());

    // ------------------------------------------------------------ DPI and report rate

    /// <summary>(min, max, step) from the sensor's DPI list.</summary>
    public (int Min, int Max, int Step) DpiRange(int sensor = 0) => ParseDpiList(Call(AdjustableDpi, 1, [(byte)sensor]).AsSpan(1));

    public static (int Min, int Max, int Step) ParseDpiList(ReadOnlySpan<byte> payload)
    {
        var plain = new List<int>();
        int step = 1;
        for (int i = 0; i + 1 < payload.Length; i += 2)
        {
            int v = payload[i] << 8 | payload[i + 1];
            if (v == 0) break;
            if (v >> 13 == 0b111) { if (step == 1) step = v & 0x1FFF; }
            else plain.Add(v);
        }
        return (plain.Min(), plain.Max(), step);
    }

    public int GetDpi(int sensor = 0)
    {
        var r = Call(AdjustableDpi, 2, [(byte)sensor]);
        return r[1] << 8 | r[2];
    }

    /// <summary>Temporary in onboard mode: the next profile or DPI change overrides it.</summary>
    public void SetDpi(int dpi, int sensor = 0) => Call(AdjustableDpi, 3, [(byte)sensor, (byte)(dpi >> 8), (byte)dpi]);

    public IReadOnlyList<int> ReportIntervals()
    {
        int mask = Call(ReportRate, 0)[0];
        return Enumerable.Range(0, 8).Where(n => (mask & (1 << n)) != 0).Select(n => n + 1).ToList();
    }

    public int GetReportInterval() => Call(ReportRate, 1)[0];

    public void SetReportInterval(int ms) => Call(ReportRate, 2, [(byte)ms]);

    // ------------------------------------------------------------ LEDs

    public IReadOnlyList<LedZone> LedZones()
    {
        if (_zones is null)
        {
            var zones = new List<LedZone>();
            int count = Call(ColorLedEffects, 0)[0];
            for (int z = 0; z < count; z++)
            {
                var zi = Call(ColorLedEffects, 1, [(byte)z]);
                var effects = new Dictionary<int, int>();
                for (int e = 0; e < zi[3]; e++)
                {
                    var ei = Call(ColorLedEffects, 2, [(byte)z, (byte)e]);
                    effects[ei[2] << 8 | ei[3]] = e;
                }
                zones.Add(new LedZone(z, zi[1] << 8 | zi[2], effects));
            }
            _zones = zones;
        }
        return _zones;
    }

    /// <summary>Show an LED effect on a zone right now. persistence 0 = RAM only.</summary>
    public void SetLed(int zone, LedEffect effect, int persistence = 0)
    {
        var z = LedZones()[zone];
        if (!z.Effects.TryGetValue((int)effect.Effect, out int effectIndex))
            throw new ArgumentException(L("Zone {0} kennt Effekt 0x{1:X2} nicht", zone, (byte)effect.Effect));
        var p = effect.Encode();
        if (effect.Effect == LedEffectType.Fixed) p[4] = 0x02; // no ramp, as G HUB does for live colors
        var parameters = new byte[13];
        parameters[0] = (byte)zone;
        parameters[1] = (byte)effectIndex;
        p.AsSpan(1, 10).CopyTo(parameters.AsSpan(2));
        parameters[12] = (byte)persistence;
        Call(ColorLedEffects, 3, parameters);
    }

    public void SetLedSoftwareControl(bool on) => Call(ColorLedEffects, 8, on ? [1, 1] : [0, 0]);

    /// <summary>
    /// One frame of a live effect: a fixed colour, RAM only, no fade. A lost frame is not sent
    /// again (the next one follows anyway), so a busy mouse never stalls the effect.
    /// </summary>
    public void SetLiveColor(int zone, Rgb color)
    {
        var z = LedZones()[zone];
        var parameters = new byte[13];
        parameters[0] = (byte)zone;
        parameters[1] = (byte)z.Effects[(int)LedEffectType.Fixed];
        parameters[2] = color.R; parameters[3] = color.G; parameters[4] = color.B;
        parameters[5] = 0x02; // no ramp
        Call(ColorLedEffects, 3, parameters, retries: 0, timeoutMs: 100);
    }

    // ------------------------------------------------------------ button spy

    public int SpyButtonCount() => Call(ButtonSpy, 0)[0];
    public void SpyStart() => Call(ButtonSpy, 1);
    public void SpyStop() => Call(ButtonSpy, 2);
    public IReadOnlyList<byte> SpyMapping() => Call(ButtonSpy, 3).Take(SpyButtonCount()).ToList();
}
