using System.Text;

namespace G502Hub.Core.Onboard;

/// <summary>
/// A profile sector, profile format 2 (protocol §3.6). Decoding keeps the raw sector;
/// encoding writes the known fields on top of it, so unknown bytes survive untouched.
/// </summary>
public sealed class Profile
{
    public const int ButtonSlots = 16;
    public const int NameUnits = 24;
    public const int PhysicalButtons = 11;

    public byte ReportIntervalMs { get; set; }
    public byte DefaultDpiIndex { get; set; }
    public byte ShiftDpiIndex { get; set; }
    public ushort[] Dpi { get; } = new ushort[5];
    public Rgb Color { get; set; }
    public byte AngleSnapping { get; set; }
    public Binding[] Buttons { get; } = new Binding[ButtonSlots];
    public Binding[] GShift { get; } = new Binding[ButtonSlots];
    /// <summary>null = the firmware's default name (all 0xFF).</summary>
    public string? Name { get; set; }
    public LedEffect[] Leds { get; } = new LedEffect[2];
    public LedEffect[] AltLeds { get; } = new LedEffect[2];
    public byte[] Raw { get; private set; } = [];

    public int ReportRateHz => ReportIntervalMs == 0 ? 0 : 1000 / ReportIntervalMs;

    /// <summary>CRC matches and the header holds plausible values. The firmware ignores
    /// sectors that fail this and falls back to its factory (ROM) profiles.</summary>
    public bool LooksValid => Crc16.IsValid(Raw) && ReportIntervalMs is 1 or 2 or 4 or 8
        && DefaultDpiIndex < 5 && ShiftDpiIndex < 5 && DpiLevels().Count > 0
        && DpiLevels().All(l => l.Dpi is >= 100 and <= 25600);

    public static Profile Decode(ReadOnlySpan<byte> data)
    {
        var p = new Profile
        {
            Raw = data.ToArray(),
            ReportIntervalMs = data[0],
            DefaultDpiIndex = data[1],
            ShiftDpiIndex = data[2],
            Color = new Rgb(data[13], data[14], data[15]),
            AngleSnapping = data[17],
            Name = DecodeName(data.Slice(160, 2 * NameUnits)),
        };
        for (int i = 0; i < 5; i++) p.Dpi[i] = (ushort)(data[3 + 2 * i] | data[4 + 2 * i] << 8);
        for (int i = 0; i < ButtonSlots; i++)
        {
            p.Buttons[i] = Binding.Decode(data.Slice(32 + 4 * i, 4));
            p.GShift[i] = Binding.Decode(data.Slice(96 + 4 * i, 4));
        }
        p.Leds[0] = LedEffect.Decode(data.Slice(208, 11));
        p.Leds[1] = LedEffect.Decode(data.Slice(219, 11));
        p.AltLeds[0] = LedEffect.Decode(data.Slice(230, 11));
        p.AltLeds[1] = LedEffect.Decode(data.Slice(241, 11));
        return p;
    }

    public byte[] Encode()
    {
        var o = (byte[])Raw.Clone();
        o[0] = ReportIntervalMs;
        o[1] = DefaultDpiIndex;
        o[2] = ShiftDpiIndex;
        for (int i = 0; i < 5; i++)
        {
            o[3 + 2 * i] = (byte)Dpi[i];
            o[4 + 2 * i] = (byte)(Dpi[i] >> 8);
        }
        o[13] = Color.R; o[14] = Color.G; o[15] = Color.B;
        o[17] = AngleSnapping;
        for (int i = 0; i < ButtonSlots; i++)
        {
            Buttons[i].Encode().CopyTo(o, 32 + 4 * i);
            GShift[i].Encode().CopyTo(o, 96 + 4 * i);
        }
        EncodeName(Name).CopyTo(o, 160);
        int[] offsets = [208, 219, 230, 241];
        LedEffect[] leds = [Leds[0], Leds[1], AltLeds[0], AltLeds[1]];
        for (int i = 0; i < 4; i++) leds[i].Encode().CopyTo(o, offsets[i]);
        return Crc16.Seal(o);
    }

    /// <summary>(slot, dpi) for every enabled DPI slot.</summary>
    public IReadOnlyList<(int Slot, int Dpi)> DpiLevels() =>
        Dpi.Select((d, i) => (i, (int)d)).Where(x => x.Item2 is not (0 or 0xFFFF)).ToList();

    public Profile Clone() => Decode(Encode());

    private static string? DecodeName(ReadOnlySpan<byte> raw)
    {
        bool allFF = true;
        foreach (var b in raw) if (b != 0xFF) { allFF = false; break; }
        if (allFF) return null;
        var s = Encoding.Unicode.GetString(raw);
        int nul = s.IndexOf('\0');
        return nul >= 0 ? s[..nul] : s;
    }

    private static byte[] EncodeName(string? name)
    {
        var o = new byte[2 * NameUnits];
        if (name is null)
        {
            Array.Fill(o, (byte)0xFF);
            return o;
        }
        if (name.Length > NameUnits) name = name[..NameUnits];
        Encoding.Unicode.GetBytes(name).CopyTo(o, 0);
        return o;
    }
}
