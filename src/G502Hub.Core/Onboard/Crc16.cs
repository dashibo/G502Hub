namespace G502Hub.Core.Onboard;

/// <summary>CRC-16/CCITT-FALSE (poly 0x1021, init 0xFFFF), as used by Logitech onboard memory.</summary>
public static class Crc16
{
    public static ushort Compute(ReadOnlySpan<byte> data, ushort crc = 0xFFFF)
    {
        foreach (var b in data)
        {
            crc ^= (ushort)(b << 8);
            for (int i = 0; i < 8; i++)
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc;
    }

    /// <summary>True when the last two bytes hold the big-endian CRC of the rest.</summary>
    public static bool IsValid(ReadOnlySpan<byte> sector) =>
        sector.Length >= 2 && Compute(sector[..^2]) == (sector[^2] << 8 | sector[^1]);

    /// <summary>A copy of the sector with a fresh big-endian CRC in its last two bytes.</summary>
    public static byte[] Seal(ReadOnlySpan<byte> sector)
    {
        var copy = sector.ToArray();
        var crc = Compute(copy.AsSpan(0, copy.Length - 2));
        copy[^2] = (byte)(crc >> 8);
        copy[^1] = (byte)crc;
        return copy;
    }
}
