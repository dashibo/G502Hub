namespace G502Hub.Core.Onboard;

/// <summary>One directory entry. Flag is the reserved byte: 0x00 when libratbag/Solaar
/// wrote the directory, 0xFF in ROM and G HUB-written ones. It is preserved.</summary>
public sealed record DirEntry(ushort Sector, bool Enabled, byte Flag = 0x00)
{
    public byte[] Encode() => [(byte)(Sector >> 8), (byte)Sector, (byte)(Enabled ? 1 : 0), Flag];
}

/// <summary>The profile directory in sector 0x0000 (protocol §3.5).</summary>
public sealed class ProfileDirectory
{
    public List<DirEntry> Entries { get; }
    public byte[] Terminator { get; }
    public byte[] Raw { get; }

    public ProfileDirectory(List<DirEntry> entries, byte[]? terminator = null, byte[]? raw = null)
    {
        Entries = entries;
        Terminator = terminator ?? [0xFF, 0xFF, 0x00, 0x00];
        Raw = raw ?? [];
    }

    /// <summary>The directory, or null when the sector was never written.</summary>
    public static ProfileDirectory? Decode(ReadOnlySpan<byte> data)
    {
        var body = data[..^2];
        if (!body.ContainsAnyExcept((byte)0) || !body.ContainsAnyExcept((byte)0xFF)) return null;
        var entries = new List<DirEntry>();
        for (int off = 0; off < data.Length - 6; off += 4)
        {
            var sector = (ushort)(data[off] << 8 | data[off + 1]);
            if (sector == 0xFFFF) return new ProfileDirectory(entries, data.Slice(off, 4).ToArray(), data.ToArray());
            entries.Add(new DirEntry(sector, data[off + 2] != 0, data[off + 3]));
        }
        throw new InvalidDataException("profile directory has no terminator");
    }

    public byte[] Encode(int size)
    {
        byte[] o;
        int oldEnd = 0;
        if (Raw.Length == size)
        {
            o = (byte[])Raw.Clone();
            oldEnd = 4 * ((Decode(Raw)?.Entries.Count ?? 0) + 1);
        }
        else
        {
            o = new byte[size];
            Array.Fill(o, (byte)0xFF);
        }
        var block = Entries.SelectMany(e => e.Encode()).Concat(Terminator).ToArray();
        block.CopyTo(o, 0);
        for (int i = block.Length; i < oldEnd; i++) o[i] = 0xFF;
        return Crc16.Seal(o);
    }
}
