using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using G502Hub.Core.Onboard;
using G502Hub.Core.Rules;

namespace G502Hub.App.Services;

/// <summary>Turns pictures (files, cover streams, program icons) into two LED colours.</summary>
public static class CoverImage
{
    private const int Size = 48; // enough for the main colours, quick to scan

    public static (Rgb Dpi, Rgb Logo)? FromFile(string path)
    {
        try
        {
            using var s = File.OpenRead(path);
            return FromStream(s);
        }
        catch (Exception) { return null; }
    }

    public static (Rgb Dpi, Rgb Logo)? FromStream(Stream stream)
    {
        try
        {
            var mem = new MemoryStream();
            stream.CopyTo(mem);
            mem.Position = 0;
            var frame = BitmapDecoder.Create(mem, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            BitmapSource src = frame;
            double scale = Math.Min(1.0, (double)Size / Math.Max(frame.PixelWidth, frame.PixelHeight));
            if (scale < 1) src = new TransformedBitmap(src, new ScaleTransform(scale, scale));
            src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[src.PixelWidth * src.PixelHeight * 4];
            src.CopyPixels(pixels, src.PixelWidth * 4, 0);
            return CoverColors.FromPixels(pixels);
        }
        catch (Exception) { return null; }
    }

    /// <summary>Colours of a program's icon, when there is no cover.</summary>
    public static (Rgb Dpi, Rgb Logo)? FromProgramIcon(string exePath)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
            if (icon is null) return null;
            using var bmp = icon.ToBitmap();
            using var mem = new MemoryStream();
            bmp.Save(mem, System.Drawing.Imaging.ImageFormat.Png);
            mem.Position = 0;
            return FromStream(mem);
        }
        catch (Exception) { return null; }
    }
}

/// <summary>
/// Live effect "Cover": shows the colours of the current cover (set from outside) and fades
/// softly when they change, e.g. with the next song.
/// </summary>
public sealed class CoverSource(Func<(Rgb Dpi, Rgb Logo)?> colours, Rgb fallback) : ILiveSource
{
    private double _dr = fallback.R, _dg = fallback.G, _db = fallback.B, _lr = fallback.R, _lg = fallback.G, _lb = fallback.B;

    public int Fps => 20;

    public (Rgb Dpi, Rgb Logo) Frame(double seconds)
    {
        var (dpi, logo) = colours() ?? (fallback, fallback);
        const double k = 0.15; // about a second for a full change
        _dr += (dpi.R - _dr) * k; _dg += (dpi.G - _dg) * k; _db += (dpi.B - _db) * k;
        _lr += (logo.R - _lr) * k; _lg += (logo.G - _lg) * k; _lb += (logo.B - _lb) * k;
        return (new Rgb((byte)_dr, (byte)_dg, (byte)_db), new Rgb((byte)_lr, (byte)_lg, (byte)_lb));
    }

    public void Dispose() { }
}
