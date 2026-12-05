using System.Collections.Concurrent;
using G502Hub.Core.Hid;

namespace G502Hub.Core.Hidpp;

public sealed class HidppException : Exception
{
    public static readonly IReadOnlyDictionary<int, string> Names = new Dictionary<int, string>
    {
        [0x01] = "unknown", [0x02] = "invalid argument", [0x03] = "out of range",
        [0x04] = "hardware error", [0x05] = "not allowed", [0x06] = "invalid feature index",
        [0x07] = "invalid function", [0x08] = "busy", [0x09] = "unsupported",
    };

    public const int InvalidArgument = 0x02, HardwareError = 0x04, Busy = 0x08, Unsupported = 0x09;

    public int Code { get; }

    public HidppException(int code, int featureIndex, int function)
        : base($"HID++ error 0x{code:X2} ({Names.GetValueOrDefault(code, "?")}) on feature index {featureIndex} function {function}")
    {
        Code = code;
    }
}

/// <summary>An unsolicited report from the device (software id 0).</summary>
public sealed record HidppEvent(byte FeatureIndex, byte EventId, byte[] Params)
{
    public override string ToString() => $"Event(idx={FeatureIndex}, id={EventId}, {Convert.ToHexString(Params)})";
}

/// <summary>
/// HID++ 2.0 framing over Windows HID (see docs/protocol.md §1 of the Linux project).
/// All requests go out as long reports (0x11, 20 bytes) on the long collection, which
/// the protocol always allows and the G502 HERO answers in kind.
/// </summary>
public sealed class HidppTransport : IDisposable
{
    public const byte Short = 0x10, Long = 0x11, Corded = 0xFF;
    public const ushort UsagePageVendor = 0xFF00;

    // Free software ids. Skipped: kernel (1), OpenRGB (7), libratbag (8), Solaar (B), G HUB (D)
    // and firmware self-enumeration (F). Every request takes the next one, so a late copy of a
    // reply would have to be nine requests late to be mistaken for an answer.
    private static readonly byte[] FreeSwIds = [0x2, 0x3, 0x4, 0x5, 0x6, 0x9, 0xA, 0xC, 0xE];

    private readonly IHidChannel _long;
    private readonly IHidChannel? _short;
    private readonly BlockingCollection<byte[]> _replies = new(new ConcurrentQueue<byte[]>(), 256);
    private readonly Dictionary<ushort, byte?> _features = new() { [0x0000] = 0 };
    private readonly object _requestLock = new();

    public byte DeviceIndex { get; }

    /// <summary>How many requests went unanswered and had to be sent again (diagnostics).</summary>
    public int LostReplies { get; private set; }

    /// <summary>Minimum pause between the mouse's last report and the next request, in ms.</summary>
    public double GapMs { get; set; } = MinGapMs;
    private readonly byte[] _swIds;
    private int _nextSw;

    /// <summary>The software ids this process rotates through (shown for diagnostics).</summary>
    public string SwId => string.Join("/", _swIds.Select(s => s.ToString("X")));

    /// <summary>Raised on a HID read thread for each device event.</summary>
    public event Action<HidppEvent>? EventReceived;

    public event Action<Exception>? Disconnected;

    public HidppTransport(IHidChannel longCollection, IHidChannel? shortCollection = null, byte deviceIndex = Corded)
    {
        _long = longCollection;
        _short = shortCollection;
        DeviceIndex = deviceIndex;
        _swIds = FreeSwIds;
        _nextSw = Environment.ProcessId % FreeSwIds.Length;
        _long.ReportReceived += OnReport;
        _long.Disconnected += e => Disconnected?.Invoke(e);
        if (_short is not null) _short.ReportReceived += OnReport;
    }

    /// <summary>Find and open the HID++ collections of a device.</summary>
    public static HidppTransport Open(ushort vendorId, ushort productId)
    {
        var all = HidDevice.Enumerate(vendorId, productId);
        var longInfo = all.FirstOrDefault(d => d.UsagePage == UsagePageVendor && d.OutputReportLength == 20)
            ?? throw new DeviceNotFoundException($"No HID++ long collection for {vendorId:X4}:{productId:X4}");
        var shortInfo = all.FirstOrDefault(d => d.UsagePage == UsagePageVendor && d.OutputReportLength == 7);
        var longDev = HidDevice.Open(longInfo);
        HidDevice? shortDev = null;
        try { if (shortInfo is not null) shortDev = HidDevice.Open(shortInfo); }
        catch (IOException) { /* reading short reports is optional */ }
        return new HidppTransport(longDev, shortDev);
    }

    // G502HUB_TRACE=1 traces to stderr, G502HUB_TRACE_FILE=<path> to a file (for the GUI app)
    private static readonly TextWriter? TraceOut = OpenTrace();
    private static bool Trace => TraceOut is not null;

    private static TextWriter? OpenTrace()
    {
        var file = Environment.GetEnvironmentVariable("G502HUB_TRACE_FILE");
        if (!string.IsNullOrEmpty(file))
        {
            try
            {
                // shared, so the app and the CLI can trace into the same file
                var stream = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                return TextWriter.Synchronized(new StreamWriter(stream) { AutoFlush = true });
            }
            catch (IOException) { return null; } // tracing must never stop the program
        }
        return Environment.GetEnvironmentVariable("G502HUB_TRACE") == "1" ? Console.Error : null;
    }

    internal static void TraceLine(string text) => TraceOut?.WriteLine($"{Environment.TickCount64 % 100000,5} {text}");

    // The G502 drops a request that follows its previous reply too closely, so every request
    // waits until at least this long after the last report from the mouse.
    private static readonly double MinGapMs =
        double.TryParse(Environment.GetEnvironmentVariable("G502HUB_GAP_MS"), System.Globalization.CultureInfo.InvariantCulture, out var g) ? g : 2.0;
    private long _lastReportTicks;

    private void PaceRequest()
    {
        long due = Interlocked.Read(ref _lastReportTicks) + (long)(GapMs * System.Diagnostics.Stopwatch.Frequency / 1000);
        var spin = new SpinWait();
        while (System.Diagnostics.Stopwatch.GetTimestamp() < due) spin.SpinOnce(-1);
    }

    private void OnReport(byte[] data)
    {
        Interlocked.Exchange(ref _lastReportTicks, System.Diagnostics.Stopwatch.GetTimestamp());
        if (Trace) TraceLine("r " + Convert.ToHexString(data));
        if (data.Length < 5 || (data[0] != Short && data[0] != Long) || data[1] != DeviceIndex) return;
        bool isError = data[2] == 0xFF || data[2] == 0x8F;
        if (!isError && (data[3] & 0x0F) == 0)
        {
            EventReceived?.Invoke(new HidppEvent(data[2], (byte)(data[3] >> 4), data[4..]));
            return;
        }
        _replies.TryAdd(data);
    }

    /// <summary>
    /// Send a request and return the 16 parameter bytes of the reply.
    /// The software id changes with every send: the G502 sometimes answers twice, and replies
    /// such as memoryRead carry no address, so a late copy must never match the next request.
    /// </summary>
    public byte[] Request(byte featureIndex, byte function, ReadOnlySpan<byte> parameters = default,
        int timeoutMs = 40, int retries = 5, int echoMs = 0, bool resend = true)
    {
        if (parameters.Length > 16) throw new ArgumentException("at most 16 parameter bytes", nameof(parameters));
        var msg = new byte[20];
        msg[0] = Long; msg[1] = DeviceIndex; msg[2] = featureIndex;
        parameters.CopyTo(msg.AsSpan(4));

        // The cross-process lock keeps the app and the CLI from interleaving single requests too
        using var deviceLock = G502Hub.Core.Device.DeviceLock.Acquire();
        // Every attempt of this request, by its function/software-id byte. The mouse sometimes
        // answers one request late (only when the next one arrives); an answer to an earlier
        // attempt is just as good, since all attempts are the same request.
        Span<byte> sent = stackalloc byte[16];
        int sentCount = 0;
        lock (_requestLock)
        {
            while (_replies.TryTake(out _)) { } // drop stale replies of earlier requests
            for (int attempt = 0; ; attempt++)
            {
                byte sw = _swIds[_nextSw++ % _swIds.Length];
                byte[] output;
                if (attempt == 0 || resend)
                {
                    msg[3] = (byte)((function << 4) | sw);
                    if (sentCount < sent.Length) sent[sentCount++] = msg[3];
                    output = msg;
                }
                else
                {
                    // Not safe to repeat (a memory chunk would be taken twice): send a harmless ping
                    // instead. A mouse that is one answer behind then releases the one we wait for.
                    output = new byte[20];
                    output[0] = Long; output[1] = DeviceIndex; output[2] = 0; output[3] = (byte)(0x10 | sw);
                    output[6] = 0x5A;
                }
                if (Trace) TraceLine("w " + Convert.ToHexString(output));
                PaceRequest();
                _long.Write(output);
                // Each retry waits longer: the mouse sometimes ignores requests for half a second
                var deadline = Environment.TickCount64 + timeoutMs * (attempt + 1);
                try
                {
                    while (true)
                    {
                        int left = (int)(deadline - Environment.TickCount64);
                        if (left <= 0 || !_replies.TryTake(out var data, left)) break;
                        if ((data[2] == 0xFF || data[2] == 0x8F) && data[3] == featureIndex && sent[..sentCount].Contains(data[4]))
                            throw new HidppException(data.Length > 5 ? data[5] : 0, featureIndex, function);
                        if (data[2] == featureIndex && sent[..sentCount].Contains(data[3]))
                        {
                            var reply = new byte[16];
                            data.AsSpan(4, Math.Min(16, data.Length - 4)).CopyTo(reply);
                            // Some functions (setCurrentProfile, memoryWriteEnd) are answered a second
                            // time when the mouse has finished; it drops requests until then
                            if (echoMs > 0) AwaitEcho(featureIndex, data[3], echoMs);
                            return reply;
                        }
                        // a late answer to an earlier request, a ping, or another program: ignore
                    }
                }
                catch (HidppException e) when (e.Code == HidppException.Busy && attempt < retries)
                {
                    Thread.Sleep(10);
                    continue;
                }
                LostReplies++;
                if (attempt >= retries)
                    throw new TimeoutException($"No reply for feature index {featureIndex} function {function}");
                Thread.Sleep(10);
            }
        }
    }

    private void AwaitEcho(byte featureIndex, byte funcSw, int echoMs)
    {
        var deadline = Environment.TickCount64 + echoMs;
        while (true)
        {
            int left = (int)(deadline - Environment.TickCount64);
            if (left <= 0 || !_replies.TryTake(out var data, left)) return;
            if (data[2] == featureIndex && data[3] == funcSw) return;
        }
    }

    /// <summary>Resolve a feature id to its index on this device, or null.</summary>
    public byte? FeatureIndex(ushort featureId)
    {
        lock (_features)
        {
            if (_features.TryGetValue(featureId, out var cached)) return cached;
        }
        var reply = Request(0, 0, [(byte)(featureId >> 8), (byte)featureId]);
        byte? idx = reply[0] == 0 ? null : reply[0];
        lock (_features) _features[featureId] = idx;
        return idx;
    }

    /// <summary>The index of a feature that was already resolved, without asking the device.
    /// Safe on the HID read thread, where a request would wait for itself.</summary>
    public byte? CachedFeatureIndex(ushort featureId)
    {
        lock (_features) return _features.GetValueOrDefault(featureId);
    }

    public (int Major, int Minor) ProtocolVersion()
    {
        var r = Request(0, 1, [0, 0, 0x5A]);
        return (r[0], r[1]);
    }

    public void Dispose()
    {
        _long.Dispose();
        _short?.Dispose();
        _replies.Dispose();
    }
}

public class DeviceNotFoundException(string message) : Exception(message);
