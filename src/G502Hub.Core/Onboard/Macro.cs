using G502Hub.Core.Keys;

namespace G502Hub.Core.Onboard;

public enum MacroOp : byte
{
    Noop = 0x00, WaitRelease = 0x01, RepeatWhilePressed = 0x02, RepeatForever = 0x03,
    Wheel = 0x20, HWheel = 0x21, Delay = 0x40, ButtonDown = 0x41, ButtonUp = 0x42,
    KeyDown = 0x43, KeyUp = 0x44, ConsumerDown = 0x45, ConsumerUp = 0x46,
    Jump = 0x60, Move = 0x61, End = 0xFF,
}

/// <summary>One macro instruction. A, B, C are the operands, depending on the opcode.</summary>
public readonly record struct MacroStep(MacroOp Op, int A = 0, int B = 0, int C = 0)
{
    public string Describe() => Op switch
    {
        MacroOp.KeyDown => "↓ " + HidKeys.ComboName((byte)A, (byte)B),
        MacroOp.KeyUp => "↑ " + HidKeys.ComboName((byte)A, (byte)B),
        MacroOp.ConsumerDown => "↓ " + HidKeys.ConsumerName((ushort)A),
        MacroOp.ConsumerUp => "↑ " + HidKeys.ConsumerName((ushort)A),
        MacroOp.Delay => L("Warten {0} ms", A),
        MacroOp.ButtonDown => L("↓ Maustaste 0x{0:X4}", A),
        MacroOp.ButtonUp => L("↑ Maustaste 0x{0:X4}", A),
        MacroOp.Wheel => L("Scrollen {0}", A),
        MacroOp.HWheel => L("Horizontal scrollen {0}", A),
        MacroOp.Move => L("Bewegen {0},{1}", A, B),
        _ => Op.ToString(),
    };
}

/// <summary>Onboard macro format 1 (protocol §3.8). Instruction length follows from op &amp; 0xE0.</summary>
public static class MacroCodec
{
    public const int MaxSteps = 4096;

    public static int StepLength(byte op) => op == 0xFF ? 1 : (op & 0xE0) switch
    {
        0x00 => 1, 0x20 => 2, 0x40 => 3, 0x60 => 5,
        _ => throw new InvalidDataException($"unknown macro opcode 0x{op:X2}"),
    };

    private static int Signed(int value, int bits) => value >= 1 << (bits - 1) ? value - (1 << bits) : value;

    public static MacroStep DecodeStep(ReadOnlySpan<byte> d)
    {
        var op = (MacroOp)d[0];
        if (!Enum.IsDefined(op)) throw new InvalidDataException($"unknown macro opcode 0x{d[0]:X2}");
        return op switch
        {
            MacroOp.Wheel or MacroOp.HWheel => new(op, Signed(d[1], 8)),
            MacroOp.Delay or MacroOp.ButtonDown or MacroOp.ButtonUp or MacroOp.ConsumerDown or MacroOp.ConsumerUp => new(op, d[1] << 8 | d[2]),
            MacroOp.KeyDown or MacroOp.KeyUp => new(op, d[1], d[2]),
            MacroOp.Jump => new(op, d[1], d[2], d[3] << 8 | d[4]),
            MacroOp.Move => new(op, Signed(d[1] << 8 | d[2], 16), Signed(d[3] << 8 | d[4], 16)),
            _ => new(op),
        };
    }

    public static byte[] EncodeStep(MacroStep s)
    {
        byte op = (byte)s.Op;
        return s.Op switch
        {
            MacroOp.Wheel or MacroOp.HWheel => [op, (byte)s.A],
            MacroOp.Delay or MacroOp.ButtonDown or MacroOp.ButtonUp or MacroOp.ConsumerDown or MacroOp.ConsumerUp => [op, (byte)(s.A >> 8), (byte)s.A],
            MacroOp.KeyDown or MacroOp.KeyUp => [op, (byte)s.A, (byte)s.B],
            MacroOp.Jump => [op, (byte)s.A, (byte)s.B, (byte)(s.C >> 8), (byte)s.C],
            MacroOp.Move => [op, (byte)(s.A >> 8), (byte)s.A, (byte)(s.B >> 8), (byte)s.B],
            _ => [op],
        };
    }

    /// <summary>Encode steps contiguously, appending End when missing.</summary>
    public static byte[] Encode(IEnumerable<MacroStep> steps)
    {
        var list = steps.ToList();
        if (list.Count == 0 || list[^1].Op != MacroOp.End) list.Add(new MacroStep(MacroOp.End));
        return list.SelectMany(EncodeStep).ToArray();
    }

    /// <summary>Decode a macro at (page, offset), following jumps across sectors.</summary>
    public static List<MacroStep> Decode(Func<int, byte[]> readSector, int page, int offset)
    {
        var steps = new List<MacroStep>();
        var cache = new Dictionary<int, byte[]>();
        while (steps.Count < MaxSteps)
        {
            if (!cache.TryGetValue(page, out var data)) cache[page] = data = readSector(page);
            var span = data.AsSpan(offset);
            var step = DecodeStep(span);
            if (step.Op == MacroOp.Jump)
            {
                page = step.B;
                offset = step.C;
                continue;
            }
            steps.Add(step);
            if (step.Op == MacroOp.End) return steps;
            offset += StepLength((byte)step.Op);
        }
        throw new InvalidDataException("macro does not terminate");
    }
}
