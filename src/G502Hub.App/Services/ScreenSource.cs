using System.Runtime.InteropServices;
using G502Hub.Core.Onboard;

namespace G502Hub.App.Services;

/// <summary>
/// Screen sampler: the primary screen is shrunk to 64 × 36 pixels with GDI (cheap, no
/// dependencies), each zone averages its area (whole, centre, an edge), colours are made a bit
/// more vivid and smoothed over time. Protected video (DRM) shows as black.
/// </summary>
public sealed class ScreenSource : ILiveSource
{
    private const int W = 64, H = 36;
    private readonly string _areaDpi, _areaLogo;
    private readonly IntPtr _memDc, _bitmap, _old;
    private readonly IntPtr _bits;
    private (double R, double G, double B) _dpi, _logo;

    public int Fps => 25;

    public ScreenSource(string areaDpi, string areaLogo)
    {
        _areaDpi = areaDpi;
        _areaLogo = areaLogo;
        var screen = GetDC(IntPtr.Zero);
        _memDc = CreateCompatibleDC(screen);
        var bmi = new BITMAPINFO { biSize = 40, biWidth = W, biHeight = -H, biPlanes = 1, biBitCount = 32 };
        _bitmap = CreateDIBSection(screen, ref bmi, 0, out _bits, IntPtr.Zero, 0);
        ReleaseDC(IntPtr.Zero, screen);
        if (_bitmap == IntPtr.Zero) throw new InvalidOperationException(L("Bildschirmaufnahme nicht möglich"));
        _old = SelectObject(_memDc, _bitmap);
        SetStretchBltMode(_memDc, 4); // HALFTONE: averages instead of skipping pixels
    }

    public (Rgb Dpi, Rgb Logo) Frame(double t)
    {
        var screen = GetDC(IntPtr.Zero);
        int sw = GetSystemMetrics(0), sh = GetSystemMetrics(1);
        StretchBlt(_memDc, 0, 0, W, H, screen, 0, 0, sw, sh, 0x00CC0020);
        ReleaseDC(IntPtr.Zero, screen);
        var px = new int[W * H];
        Marshal.Copy(_bits, px, 0, px.Length);
        _dpi = Smooth(_dpi, Average(px, _areaDpi));
        _logo = Smooth(_logo, Average(px, _areaLogo));
        return (Vivid(_dpi), Vivid(_logo));
    }

    private static (double, double, double) Average(int[] px, string area)
    {
        var (x0, y0, x1, y1) = area switch
        {
            "center" => (W / 4, H / 4, W * 3 / 4, H * 3 / 4),
            "left" => (0, 0, W / 5, H),
            "right" => (W * 4 / 5, 0, W, H),
            "top" => (0, 0, W, H / 5),
            "bottom" => (0, H * 4 / 5, W, H),
            _ => (0, 0, W, H),
        };
        double r = 0, g = 0, b = 0;
        int n = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                int c = px[y * W + x];
                r += (c >> 16) & 0xFF; g += (c >> 8) & 0xFF; b += c & 0xFF;
                n++;
            }
        return n == 0 ? (0, 0, 0) : (r / n, g / n, b / n);
    }

    private static (double, double, double) Smooth((double R, double G, double B) old, (double R, double G, double B) now) =>
        (old.R + (now.R - old.R) * 0.35, old.G + (now.G - old.G) * 0.35, old.B + (now.B - old.B) * 0.35);

    /// <summary>Averages come out greyish; push saturation and keep dark scenes dark.</summary>
    private static Rgb Vivid((double R, double G, double B) c)
    {
        var (h, s, v) = ColorMath.ToHsv(new Rgb((byte)c.R, (byte)c.G, (byte)c.B));
        return ColorMath.FromHsv(h, Math.Min(1, s * 1.6), Math.Min(1, v * 1.15));
    }

    public void Dispose()
    {
        SelectObject(_memDc, _old);
        DeleteObject(_bitmap);
        DeleteDC(_memDc);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        public int bmiColors;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, uint rop);
}
