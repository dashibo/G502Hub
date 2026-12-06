namespace G502Hub.Core.Onboard;

public enum LedEffectType : byte { Off = 0x00, Fixed = 0x01, Cycle = 0x03, Breathing = 0x0A }

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Parse(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length != 6) throw new FormatException(L("Farbe als #RRGGBB angeben"));
        return new Rgb(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..], 16));
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
}

/// <summary>
/// One 11-byte LED block of a profile (protocol §3.9). Intensity is the raw byte: 0 means 100 %.
/// Unknown bytes are kept as long as the effect type stays the same.
/// </summary>
public sealed record LedEffect(LedEffectType Effect, Rgb Color = default, ushort PeriodMs = 0, byte Intensity = 0)
{
    public const int BlockSize = 11;

    public byte[] Raw { get; init; } = [];

    public int Brightness => Intensity == 0 ? 100 : Intensity;

    public static LedEffect Decode(ReadOnlySpan<byte> raw)
    {
        var r = raw[..BlockSize].ToArray();
        var type = (LedEffectType)r[0];
        return type switch
        {
            LedEffectType.Fixed => new LedEffect(type, new Rgb(r[1], r[2], r[3])) { Raw = r },
            LedEffectType.Breathing => new LedEffect(type, new Rgb(r[1], r[2], r[3]), (ushort)(r[4] << 8 | r[5]), r[7]) { Raw = r },
            LedEffectType.Cycle => new LedEffect(type, default, (ushort)(r[6] << 8 | r[7]), r[8]) { Raw = r },
            _ => new LedEffect(type) { Raw = r },
        };
    }

    public static LedEffect Off() => new(LedEffectType.Off);
    public static LedEffect Fixed(Rgb color) => new(LedEffectType.Fixed, color);
    public static LedEffect Breathing(Rgb color, ushort periodMs = 8000, int brightness = 100) =>
        new(LedEffectType.Breathing, color, periodMs, ToIntensity(brightness));
    public static LedEffect Cycle(ushort periodMs = 8000, int brightness = 100) =>
        new(LedEffectType.Cycle, default, periodMs, ToIntensity(brightness));

    private static byte ToIntensity(int brightness)
    {
        if (brightness is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(brightness), "1-100");
        return brightness == 100 ? (byte)0 : (byte)brightness;
    }

    public byte[] Encode()
    {
        bool same = Raw.Length == BlockSize && Raw[0] == (byte)Effect;
        var o = same ? (byte[])Raw.Clone() : new byte[BlockSize];
        o[0] = (byte)Effect;
        switch (Effect)
        {
            case LedEffectType.Fixed:
                o[1] = Color.R; o[2] = Color.G; o[3] = Color.B;
                break;
            case LedEffectType.Breathing:
                o[1] = Color.R; o[2] = Color.G; o[3] = Color.B;
                o[4] = (byte)(PeriodMs >> 8); o[5] = (byte)PeriodMs;
                o[7] = Intensity;
                break;
            case LedEffectType.Cycle:
                o[6] = (byte)(PeriodMs >> 8); o[7] = (byte)PeriodMs;
                o[8] = Intensity;
                break;
        }
        return o;
    }

    public string Describe() => Effect switch
    {
        LedEffectType.Off => L("Aus"),
        LedEffectType.Fixed => L("Fest {0}", Color),
        LedEffectType.Breathing => L("Atmen {0} {1} ms {2} %", Color, PeriodMs, Brightness),
        LedEffectType.Cycle => L("Farbzyklus {0} ms {1} %", PeriodMs, Brightness),
        _ => L("Effekt 0x{0:X2}", (byte)Effect),
    };
}
