using G502Hub.Core.Onboard;
using G502Hub.Core.Services;

namespace G502Hub.App.Services;

/// <summary>Produces the two zone colours (DPI strip, logo) for one frame.</summary>
public interface ILiveSource : IDisposable
{
    /// <summary>Frames per second this source needs.</summary>
    int Fps { get; }
    (Rgb Dpi, Rgb Logo) Frame(double seconds);
}

/// <summary>
/// Runs a live effect: claims software control of the LEDs and sends a colour per zone and
/// frame to the mouse's RAM (nothing is written to flash). Stopping hands the LEDs back to the
/// profile. Frames only go out when the colour changed, and a lost frame is skipped.
/// </summary>
public sealed class LiveLighting(DeviceSession session) : IDisposable
{
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public string Effect { get; private set; } = "";
    public bool Running => _loop is { IsCompleted: false };

    /// <summary>0-100, applied to every frame.</summary>
    public int Brightness { get; set; } = 100;

    public event Action<string>? Failed;

    public async Task StartAsync(string effect, Func<ILiveSource> createSource)
    {
        await StopAsync(release: false);
        Effect = effect;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _loop = Task.Run(() => RunAsync(createSource, token), token);
    }

    public async Task StopAsync(bool release = true)
    {
        Effect = "";
        if (_cts is null) return;
        _cts.Cancel();
        try { if (_loop is not null) await _loop; } catch (OperationCanceledException) { }
        _cts.Dispose();
        _cts = null;
        _loop = null;
        if (!release || !session.IsConnected) return;
        try
        {
            await session.RunAsync(d =>
            {
                d.SetLedSoftwareControl(false);
                d.ReloadCurrentProfile(); // brings the profile's own lighting back
                return true;
            });
        }
        catch (Exception) { /* the mouse may be gone */ }
    }

    private async Task RunAsync(Func<ILiveSource> createSource, CancellationToken token)
    {
        ILiveSource source;
        try { source = createSource(); }
        catch (Exception e) { Failed?.Invoke(e.Message); return; }
        using var _ = source;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Rgb? lastDpi = null, lastLogo = null;
        long lastClaim = -10_000;
        int failures = 0;
        while (!token.IsCancellationRequested)
        {
            var frameStart = clock.ElapsedMilliseconds;
            var (dpi, logo) = source.Frame(clock.Elapsed.TotalSeconds);
            dpi = Scale(dpi); logo = Scale(logo);
            bool claim = frameStart - lastClaim > 3000; // re-claim now and then (a save releases it)
            bool sendDpi = claim || lastDpi is not { } ld || Distance(ld, dpi) > 6;
            bool sendLogo = claim || lastLogo is not { } ll || Distance(ll, logo) > 6;
            if (sendDpi || sendLogo)
            {
                try
                {
                    await session.RunAsync(d =>
                    {
                        if (claim) d.SetLedSoftwareControl(true);
                        if (sendDpi) d.SetLiveColor(0, dpi);
                        if (sendLogo) d.SetLiveColor(1, logo);
                        return true;
                    });
                    if (claim) lastClaim = frameStart;
                    if (sendDpi) lastDpi = dpi;
                    if (sendLogo) lastLogo = logo;
                    failures = 0;
                }
                catch (InvalidOperationException) { Failed?.Invoke(L("Maus nicht verbunden")); return; }
                catch (Exception) when (++failures < 100) { /* lost frame: the next one follows */ }
                catch (Exception e) { Failed?.Invoke(e.Message); return; }
            }
            int wait = (int)(1000 / source.Fps - (clock.ElapsedMilliseconds - frameStart));
            if (wait > 0) await Task.Delay(wait, token).ContinueWith(_ => { }, TaskScheduler.Default);
        }
    }

    private Rgb Scale(Rgb c) => Brightness >= 100 ? c
        : new Rgb((byte)(c.R * Brightness / 100), (byte)(c.G * Brightness / 100), (byte)(c.B * Brightness / 100));

    private static int Distance(Rgb a, Rgb b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);

    public void Dispose() => _cts?.Cancel();
}

public static class ColorMath
{
    public static Rgb FromHsv(double h, double s, double v)
    {
        h = (h % 1 + 1) % 1 * 6;
        int i = (int)h;
        double f = h - i, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
        var (r, g, b) = i switch { 0 => (v, t, p), 1 => (q, v, p), 2 => (p, v, t), 3 => (p, q, v), 4 => (t, p, v), _ => (v, p, q) };
        return new Rgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
    }

    public static (double H, double S, double V) ToHsv(Rgb c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = d == 0 ? 0 : max == r ? ((g - b) / d % 6) / 6 : max == g ? ((b - r) / d + 2) / 6 : ((r - g) / d + 4) / 6;
        return ((h + 1) % 1, max == 0 ? 0 : d / max, max);
    }

    public static Rgb Lerp(Rgb a, Rgb b, double t) => new(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}

/// <summary>A colour wave running from the DPI strip to the logo.</summary>
public sealed class WaveSource : ILiveSource
{
    public int Fps => 25;
    public (Rgb Dpi, Rgb Logo) Frame(double t) => (ColorMath.FromHsv(t / 8, 1, 1), ColorMath.FromHsv(t / 8 - 0.12, 1, 1));
    public void Dispose() { }
}

/// <summary>The DPI level as a colour: blue, green, yellow, orange, red from slow to fast.</summary>
public sealed class DpiColorSource(Func<int> level) : ILiveSource
{
    public static readonly Rgb[] Palette =
        [new(0x14, 0xB4, 0xFF), new(0x3D, 0xDC, 0x84), new(0xFF, 0xD6, 0x0A), new(0xFF, 0x8A, 0x1F), new(0xFF, 0x3B, 0x5C)];

    public int Fps => 10;

    public (Rgb Dpi, Rgb Logo) Frame(double t)
    {
        var c = Palette[Math.Clamp(level(), 0, Palette.Length - 1)];
        return (c, c);
    }

    public void Dispose() { }
}
