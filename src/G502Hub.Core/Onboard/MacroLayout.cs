namespace G502Hub.Core.Onboard;

/// <summary>
/// Places an onboard macro (format 1) into whole flash sectors. A macro starts at offset 0 of
/// its first sector; when the next instruction would not leave room for a jump (5 bytes) and the
/// CRC (2 bytes), a jump to offset 0 of the next sector is inserted (as cvuchener/hidpp does).
/// Every sector is filled with 0xFF and sealed with its CRC.
/// </summary>
public static class MacroLayout
{
    public const int JumpLength = 5;

    /// <summary>How many sectors a macro needs.</summary>
    public static int SectorsNeeded(IEnumerable<MacroStep> steps, int sectorSize) =>
        Build(steps, Enumerable.Range(0, 64).Select(i => (ushort)i).ToList(), sectorSize).Count;

    public static List<(ushort Sector, byte[] Data)> Build(IEnumerable<MacroStep> steps, IReadOnlyList<ushort> sectors, int sectorSize)
    {
        var list = steps.ToList();
        if (list.Count == 0 || list[^1].Op != MacroOp.End) list.Add(new MacroStep(MacroOp.End));
        if (list.Any(s => s.Op == MacroOp.Jump)) throw new ArgumentException("jumps are placed by the layout");

        var result = new List<(ushort, byte[])>();
        int page = 0, offset = 0;
        var buffer = Blank(sectorSize);
        foreach (var step in list)
        {
            var bytes = MacroCodec.EncodeStep(step);
            bool last = step.Op == MacroOp.End;
            int room = sectorSize - 2 - offset; // the CRC sits in the last two bytes
            if (!last && bytes.Length + JumpLength > room || last && bytes.Length > room)
            {
                if (page + 1 >= sectors.Count) throw new InvalidOperationException(L("Das Makro ist zu lang für den freien Speicher der Maus."));
                MacroCodec.EncodeStep(new MacroStep(MacroOp.Jump, 0, sectors[page + 1], 0)).CopyTo(buffer, offset);
                result.Add((sectors[page], Crc16.Seal(buffer)));
                page++;
                offset = 0;
                buffer = Blank(sectorSize);
            }
            bytes.CopyTo(buffer, offset);
            offset += bytes.Length;
        }
        result.Add((sectors[page], Crc16.Seal(buffer)));
        return result;
    }

    private static byte[] Blank(int size)
    {
        var b = new byte[size];
        Array.Fill(b, (byte)0xFF);
        return b;
    }

    /// <summary>Flash sectors that hold macros referenced by any of the given profiles,
    /// following jumps (so a chained macro keeps all of its sectors).</summary>
    public static HashSet<ushort> SectorsInUse(IEnumerable<Profile> profiles, Func<ushort, byte[]> readSector)
    {
        var used = new HashSet<ushort>();
        foreach (var p in profiles)
            foreach (var b in p.Buttons.Concat(p.GShift).OfType<MacroBinding>())
            {
                ushort page = b.Page;
                int offset = b.Offset;
                for (int guard = 0; guard < 16 && used.Add(page) | true; guard++)
                {
                    var data = readSector(page);
                    int? next = FindJump(data, offset);
                    if (next is null) break;
                    page = (ushort)next.Value;
                    offset = 0;
                }
            }
        return used;
    }

    private static int? FindJump(byte[] data, int offset)
    {
        while (offset < data.Length - 2)
        {
            byte op = data[offset];
            if (op == (byte)MacroOp.End) return null;
            if (op == (byte)MacroOp.Jump) return data[offset + 2];
            int len;
            try { len = MacroCodec.StepLength(op); } catch (InvalidDataException) { return null; }
            offset += len;
        }
        return null;
    }
}
