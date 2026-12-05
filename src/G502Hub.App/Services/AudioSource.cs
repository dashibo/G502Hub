using G502Hub.Core.Onboard;
using NAudio.Dsp;
using NAudio.Wave;

namespace G502Hub.App.Services;

/// <summary>
/// Audio visualizer: listens to whatever Windows plays (WASAPI loopback, nothing is recorded or
/// sent anywhere) and turns loudness and bands into colours.
/// Modes: "pulse" (one colour, brightness follows the volume), "spectrum" (bass on the logo,
/// mids and highs on the DPI strip), "rainbow" (the hue jumps on every beat).
/// </summary>
public sealed class AudioSource : ILiveSource
{
    private const int FftSize = 1024;
    private readonly WasapiLoopbackCapture _capture;
    private readonly string _mode;
    private readonly Rgb _color;
    private readonly Complex[] _fft = new Complex[FftSize];
    private readonly float[] _window = new float[FftSize];
    private int _filled;
    private readonly object _lock = new();
    private double _level, _bass, _mid, _high, _avgBass = 0.01, _hue;
    private double _shownLevel, _shownBass, _shownMid, _shownHigh;

    public int Fps => 30;

    public AudioSource(string mode, Rgb color)
    {
        _mode = mode;
        _color = color;
        _capture = new WasapiLoopbackCapture();
        _capture.DataAvailable += OnData;
        _capture.StartRecording();
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        var fmt = _capture.WaveFormat;
        if (fmt.Encoding != WaveFormatEncoding.IeeeFloat && fmt.Encoding != WaveFormatEncoding.Extensible) return;
        int channels = fmt.Channels, frames = e.BytesRecorded / 4 / channels;
        var span = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(e.Buffer.AsSpan(0, e.BytesRecorded));
        for (int i = 0; i < frames; i++)
        {
            float sum = 0;
            for (int c = 0; c < channels; c++) sum += span[i * channels + c];
            _window[_filled++] = sum / channels;
            if (_filled == FftSize)
            {
                Analyse(fmt.SampleRate);
                _filled = 0;
            }
        }
    }

    private void Analyse(int sampleRate)
    {
        double rms = 0;
        for (int i = 0; i < FftSize; i++)
        {
            rms += _window[i] * _window[i];
            _fft[i].X = (float)(_window[i] * FastFourierTransform.HannWindow(i, FftSize));
            _fft[i].Y = 0;
        }
        FastFourierTransform.FFT(true, 10, _fft);
        double Band(double lo, double hi)
        {
            int a = (int)(lo * FftSize / sampleRate), b = Math.Max(a + 1, (int)(hi * FftSize / sampleRate));
            double s = 0;
            for (int k = a; k < b && k < FftSize / 2; k++) s += Math.Sqrt(_fft[k].X * _fft[k].X + _fft[k].Y * _fft[k].Y);
            return s / (b - a);
        }
        lock (_lock)
        {
            _level = Math.Sqrt(rms / FftSize);
            _bass = Band(20, 160);
            _mid = Band(160, 2000);
            _high = Band(2000, 8000);
            if (_bass > _avgBass * 1.6 && _bass > 0.002) _hue = (_hue + 0.17) % 1; // a beat
            _avgBass = _avgBass * 0.95 + _bass * 0.05;
        }
    }

    public (Rgb Dpi, Rgb Logo) Frame(double t)
    {
        double level, bass, mid, high, hue;
        lock (_lock) { level = _level; bass = _bass; mid = _mid; high = _high; hue = _hue; }
        // fast attack, slow release, and a gain so ordinary volumes use the full range
        _shownLevel = Follow(_shownLevel, Math.Min(1, level * 4));
        _shownBass = Follow(_shownBass, Math.Min(1, bass * 60));
        _shownMid = Follow(_shownMid, Math.Min(1, mid * 120));
        _shownHigh = Follow(_shownHigh, Math.Min(1, high * 250));
        return _mode switch
        {
            "spectrum" => (ColorMath.FromHsv(0.55 - _shownHigh * 0.1, 1, Math.Max(0.04, (_shownMid + _shownHigh) / 2)),
                           ColorMath.FromHsv(0.02 + _shownBass * 0.06, 1, Math.Max(0.04, _shownBass))),
            "rainbow" => (ColorMath.FromHsv(hue, 1, Math.Max(0.05, _shownLevel)), ColorMath.FromHsv(hue + 0.08, 1, Math.Max(0.05, _shownLevel))),
            _ => (ColorMath.Lerp(new Rgb(0, 0, 0), _color, Math.Max(0.05, _shownLevel)), ColorMath.Lerp(new Rgb(0, 0, 0), _color, Math.Max(0.05, _shownBass))),
        };
    }

    private static double Follow(double shown, double target) => target > shown ? target : shown * 0.88 + target * 0.12;

    public void Dispose()
    {
        _capture.DataAvailable -= OnData;
        try { _capture.StopRecording(); } catch { /* already stopped */ }
        _capture.Dispose();
    }
}
