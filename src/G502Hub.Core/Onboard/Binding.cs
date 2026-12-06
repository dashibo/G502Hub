using G502Hub.Core.Keys;

namespace G502Hub.Core.Onboard;

/// <summary>One 4-byte button binding of an onboard profile (protocol §3.7).</summary>
public abstract class Binding
{
    /// <summary>The bytes this binding was decoded from (empty for new ones).</summary>
    public byte[] Raw { get; init; } = [];

    public abstract byte[] Encode();
    public abstract string Describe();

    public bool SameAs(Binding other) => Encode().AsSpan().SequenceEqual(other.Encode());

    public override string ToString() => Describe();

    public static Binding Decode(ReadOnlySpan<byte> raw)
    {
        var r = raw[..4].ToArray();
        if (r[0] == 0xFF && r[1] == 0xFF && r[2] == 0xFF && r[3] == 0xFF) return new UnassignedBinding { Raw = r };
        if (r[0] == 0x80)
        {
            switch (r[1])
            {
                case 0x00: return new DisabledBinding(r[2], r[3]) { Raw = r };
                case 0x01: return new MouseButtonBinding((ushort)(r[2] << 8 | r[3])) { Raw = r };
                case 0x02: return new KeyBinding(r[2], r[3]) { Raw = r };
                case 0x03: return new ConsumerBinding((ushort)(r[2] << 8 | r[3])) { Raw = r };
            }
        }
        else if (r[0] == 0x90)
        {
            return new SpecialBinding((SpecialFunction)r[1], r[3], r[2]) { Raw = r };
        }
        else if (r[0] < 0x80)
        {
            return new MacroBinding(r[1], (ushort)(r[2] << 8 | r[3]), r[0]) { Raw = r };
        }
        return new UnknownBinding { Raw = r };
    }
}

public enum SpecialFunction : byte
{
    Noop = 0x00, TiltLeft = 0x01, TiltRight = 0x02, DpiUp = 0x03, DpiDown = 0x04, DpiCycle = 0x05,
    DpiDefault = 0x06, DpiShift = 0x07, ProfileNext = 0x08, ProfilePrev = 0x09, ProfileCycle = 0x0A,
    GShift = 0x0B, Battery = 0x0C, ProfileSelect = 0x0D, ModeSwitch = 0x0E, Host = 0x0F,
    ScrollDown = 0x10, ScrollUp = 0x11,
}

public sealed class MouseButtonBinding(ushort mask) : Binding
{
    /// <summary>German names of the first five buttons. They are translation keys: show them with <see cref="ButtonName"/>.</summary>
    public static readonly string[] Names = ["Linksklick", "Rechtsklick", "Mittelklick", "Zurück", "Vor"];

    /// <summary>Display name of mouse button <paramref name="index"/> (0 = left) in the current language.</summary>
    public static string ButtonName(int index) =>
        index >= 0 && index < Names.Length ? L(Names[index]) : L("Taste {0}", index + 1);

    public ushort Mask { get; } = mask;

    public static MouseButtonBinding Button(int index) => new((ushort)(1 << index));

    public override byte[] Encode() => [0x80, 0x01, (byte)(Mask >> 8), (byte)Mask];

    public override string Describe()
    {
        var names = Enumerable.Range(0, 16).Where(i => (Mask & (1 << i)) != 0)
            .Select(ButtonName);
        var s = string.Join(" + ", names);
        return s.Length == 0 ? L("keine Maustaste") : s;
    }
}

public sealed class KeyBinding(byte modifiers, byte usage) : Binding
{
    public byte Modifiers { get; } = modifiers;
    public byte Usage { get; } = usage;
    public override byte[] Encode() => [0x80, 0x02, Modifiers, Usage];
    public override string Describe() => HidKeys.ComboName(Modifiers, Usage);
}

public sealed class ConsumerBinding(ushort usage) : Binding
{
    public ushort Usage { get; } = usage;
    public override byte[] Encode() => [0x80, 0x03, (byte)(Usage >> 8), (byte)Usage];
    public override string Describe() => HidKeys.ConsumerName(Usage);
}

public sealed class SpecialBinding(SpecialFunction function, byte arg = 0xFF, byte reserved = 0xFF) : Binding
{
    public SpecialFunction Function { get; } = function;
    public byte Arg { get; } = arg;
    public byte Reserved { get; } = reserved;

    public override byte[] Encode() => [0x90, (byte)Function, Reserved, Arg];

    public override string Describe() => Function switch
    {
        SpecialFunction.Noop => L("Keine Aktion"),
        SpecialFunction.TiltLeft => L("Scrollen links"),
        SpecialFunction.TiltRight => L("Scrollen rechts"),
        SpecialFunction.DpiUp => L("DPI hoch"),
        SpecialFunction.DpiDown => L("DPI runter"),
        SpecialFunction.DpiCycle => L("DPI-Zyklus"),
        SpecialFunction.DpiDefault => L("DPI Standard"),
        SpecialFunction.DpiShift => L("DPI-Shift (Sniper)"),
        SpecialFunction.ProfileNext => L("Nächstes Profil"),
        SpecialFunction.ProfilePrev => L("Vorheriges Profil"),
        SpecialFunction.ProfileCycle => L("Profil-Zyklus"),
        SpecialFunction.GShift => "G-Shift",
        SpecialFunction.Battery => L("Akkustand"),
        SpecialFunction.ProfileSelect => L("Profil {0} wählen", Arg),
        SpecialFunction.ModeSwitch => L("Modus wechseln"),
        SpecialFunction.Host => L("Host-Taste"),
        SpecialFunction.ScrollDown => L("Scrollen runter"),
        SpecialFunction.ScrollUp => L("Scrollen hoch"),
        _ => L("Sonderfunktion 0x{0:X2}", (byte)Function),
    };
}

public sealed class MacroBinding(byte page, ushort offset, byte head = 0) : Binding
{
    public byte Page { get; } = page;
    public ushort Offset { get; } = offset;
    public byte Head { get; } = head;
    public override byte[] Encode() => [Head, Page, (byte)(Offset >> 8), (byte)Offset];
    public override string Describe() => L("Makro (Sektor {0}, Offset {1})", Page, Offset);
}

/// <summary>HID "no action": the button sends nothing. Written as 80 00 FF FF.</summary>
public sealed class DisabledBinding(byte tail0 = 0xFF, byte tail1 = 0xFF) : Binding
{
    public override byte[] Encode() => [0x80, 0x00, tail0, tail1];
    public override string Describe() => L("Deaktiviert");
}

public sealed class UnassignedBinding : Binding
{
    public override byte[] Encode() => [0xFF, 0xFF, 0xFF, 0xFF];
    public override string Describe() => L("Nicht belegt");
}

public sealed class UnknownBinding : Binding
{
    public override byte[] Encode() => Raw;
    public override string Describe() => L("Roh: {0}", Convert.ToHexString(Raw));
}
