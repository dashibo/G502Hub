using G502Hub.Core.Hid;
using G502Hub.Core.Onboard;

namespace G502Hub.Core.Tests;

/// <summary>
/// A simulated G502 HERO on the HID++ long collection: feature table, onboard memory and the
/// quirks measured on the real mouse (firmware U1 74.00):
/// - setCurrentProfile and memoryWriteEnd are answered a second time ~30 ms later, and the
///   mouse drops every request that arrives in between;
/// - memoryWrite replies carry the number of chunks taken so far;
/// - memoryWriteEnd stores the sector even when its CRC is wrong (and answers error 0x04).
/// Faults can be injected: duplicated replies, and requests that are processed but whose reply
/// is lost (the case that made other tools shift sectors by 16 bytes).
/// </summary>
public sealed class FakeG502 : IHidChannel
{
    public const int SectorSize = 255;
    private const byte IdxFeatureSet = 1, IdxOnboard = 12;

    private readonly object _lock = new();
    private readonly List<(long Due, byte[] Data)> _outbox = [];
    private readonly Thread _delivery;
    private volatile bool _stop;
    private long _busyUntil;

    // memory
    public byte[][] User { get; } = Enumerable.Range(0, 16).Select(_ => Filled(0xFF)).ToArray();
    public Dictionary<ushort, byte[]> Rom { get; } = new();
    public ushort CurrentProfile { get; set; } = 1;
    public int DpiIndex { get; set; } = 1;
    public int Mode { get; set; } = 1;

    // open write transfer
    private int _writeSector = -1, _writeLen, _writeOffset, _chunks;
    private readonly byte[] _writeBuf = Filled(0xFF); // persists between transfers, like the firmware's

    // fault injection
    public bool EchoQuirk { get; set; } = true;
    public double DuplicateReplyChance { get; set; }
    /// <summary>How long a reply takes. A duplicate follows 3 ms after the reply, so it lands
    /// after the next request went out but before that request is answered.</summary>
    public int ReplyDelayMs { get; set; } = 1;
    /// <summary>The "one behind" state: each answer is only sent when the next request arrives.</summary>
    public bool Lag { get; set; }
    private byte[]? _held;
    /// <summary>Returns true for a request whose reply should be lost after it was processed.</summary>
    public Func<byte, byte, int, bool>? LoseReply { get; set; }
    /// <summary>Returns true for a request the mouse ignores completely (as when it is busy).</summary>
    public Func<byte, byte, int, bool>? DropRequest { get; set; }
    public Random Rng { get; } = new(1234);

    public int Requests { get; private set; }
    public int Dropped { get; private set; }
    public List<int> WriteChunkLog { get; } = [];
    private int _requestNo;

    public event Action<byte[]>? ReportReceived;
    public event Action<Exception>? Disconnected { add { } remove { } }

    public FakeG502()
    {
        _delivery = new Thread(DeliveryLoop) { IsBackground = true, Name = "FakeG502" };
        _delivery.Start();
    }

    public static byte[] Filled(byte b) => Enumerable.Repeat(b, SectorSize).ToArray();

    public void Dispose()
    {
        _stop = true;
        _delivery.Join(500);
    }

    // Stopwatch, not TickCount64: Windows ticks in ~15 ms steps, too coarse for reply timing
    private static long Now => System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency;

    private void Post(byte[] data, int delayMs = 0)
    {
        lock (_lock) _outbox.Add((Now + delayMs, data));
    }

    private void DeliveryLoop()
    {
        while (!_stop)
        {
            byte[]? next = null;
            lock (_lock)
            {
                int i = _outbox.FindIndex(o => o.Due <= Now);
                if (i >= 0) { next = _outbox[i].Data; _outbox.RemoveAt(i); }
            }
            if (next is null) { Thread.Yield(); continue; }
            ReportReceived?.Invoke(next);
        }
    }

    public void Write(ReadOnlySpan<byte> report)
    {
        var r = report.ToArray();
        int no = ++_requestNo;
        Requests++;
        if (Lag && _held is not null) { Post(_held, ReplyDelayMs); _held = null; }
        if (Now < Interlocked.Read(ref _busyUntil)) { Dropped++; return; } // busy: request is lost
        byte idx = r[2], fnSw = r[3], fn = (byte)(fnSw >> 4);
        if (DropRequest?.Invoke(idx, fn, no) == true) { Dropped++; return; }
        var p = r.AsSpan(4, 16).ToArray();
        byte[]? reply;
        int error = 0;
        bool echo = false;
        try
        {
            reply = Handle(idx, fn, p, ref error, ref echo);
        }
        catch (Exception)
        {
            error = 0x02;
            reply = null;
        }
        if (LoseReply?.Invoke(idx, fn, no) == true) return; // processed, but the answer never comes

        byte[] frame;
        if (error != 0) frame = [0x11, 0xFF, 0xFF, idx, fnSw, (byte)error, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        else
        {
            frame = new byte[20];
            frame[0] = 0x11; frame[1] = 0xFF; frame[2] = idx; frame[3] = fnSw;
            reply?.AsSpan(0, Math.Min(16, reply.Length)).CopyTo(frame.AsSpan(4));
        }
        if (Lag) { _held = frame; return; }
        Post(frame, ReplyDelayMs);
        if (echo && EchoQuirk)
        {
            Interlocked.Exchange(ref _busyUntil, Now + 30);
            Post((byte[])frame.Clone(), 30);
        }
        else if (DuplicateReplyChance > 0 && Rng.NextDouble() < DuplicateReplyChance)
        {
            Post((byte[])frame.Clone(), ReplyDelayMs + 3);
        }
    }

    private byte[]? Handle(byte idx, byte fn, byte[] p, ref int error, ref bool echo)
    {
        if (idx == 0 && fn == 0) // Root.getFeature
        {
            ushort id = (ushort)(p[0] << 8 | p[1]);
            byte index = id switch { 0x0001 => IdxFeatureSet, 0x8100 => IdxOnboard, 0x8110 => 13, 0x2201 => 10, 0x8060 => 11, 0x8070 => 2, _ => 0 };
            return [index, 0, 0];
        }
        if (idx == 0 && fn == 1) return [4, 2, p[2]];
        if (idx != IdxOnboard) { error = 0x07; return null; }
        switch (fn)
        {
            case 0: return [1, 2, 1, 5, 5, 11, 16, 0, SectorSize, 0x0A, 1];
            case 1: Mode = p[0]; return [];
            case 2: return [(byte)Mode];
            case 3:
                CurrentProfile = (ushort)(p[0] << 8 | p[1]);
                echo = true;
                return [];
            case 4: return [(byte)(CurrentProfile >> 8), (byte)CurrentProfile];
            case 5:
            {
                ushort sector = (ushort)(p[0] << 8 | p[1]);
                int off = p[2] << 8 | p[3];
                if (off > SectorSize - 16) { error = 0x02; return null; }
                var src = sector >= 0x0100 ? Rom[sector] : User[sector];
                return src.AsSpan(off, 16).ToArray();
            }
            case 6:
                _writeSector = p[0] << 8 | p[1];
                _writeOffset = p[2] << 8 | p[3];
                _writeLen = p[4] << 8 | p[5];
                _chunks = 0;
                return [];
            case 7:
            {
                if (_writeSector < 0) { error = 0x05; return null; }
                for (int i = 0; i < 16 && _writeOffset < _writeLen; i++) _writeBuf[_writeOffset++] = p[i];
                _chunks++;
                WriteChunkLog.Add(_chunks);
                return [(byte)(_chunks >> 8), (byte)_chunks];
            }
            case 8:
            {
                if (_writeSector < 0) { error = 0x05; return null; }
                // memoryWriteEnd commits whatever the buffer holds, even chunks of an earlier transfer
                User[_writeSector] = (byte[])_writeBuf.Clone();
                bool ok = Crc16.IsValid(_writeBuf);
                _writeSector = -1;
                echo = true;
                if (!ok) error = 0x04; // stored anyway, like the real firmware
                return [];
            }
            case 11: return [(byte)DpiIndex];
            case 12: DpiIndex = p[0]; return [];
            default: error = 0x07; return null;
        }
    }

    /// <summary>A mouse with valid profiles 1-5 copied from ROM, profile 1 active.</summary>
    public static FakeG502 WithProfiles(Func<int, byte[]> romProfile)
    {
        var f = new FakeG502();
        var romDir = new ProfileDirectory(Enumerable.Range(1, 5).Select(n => new DirEntry((ushort)(0x0100 + n), true, 0xFF)).ToList());
        f.Rom[0x0100] = romDir.Encode(SectorSize);
        for (int n = 1; n <= 5; n++)
        {
            var rom = romProfile(n);
            f.Rom[(ushort)(0x0100 + n)] = rom;
            f.User[n] = Crc16.Seal(rom);
        }
        f.User[0] = new ProfileDirectory(Enumerable.Range(1, 5).Select(n => new DirEntry((ushort)n, true)).ToList()).Encode(SectorSize);
        return f;
    }
}
