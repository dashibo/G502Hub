using G502Hub.Core.Onboard;
using Microsoft.Win32;

namespace G502Hub.Core.Rules;

/// <summary>
/// Picks two LED colours from a cover image (game artwork, album cover, program icon): the
/// strongest colour for the DPI strip and a clearly different second one for the logo.
/// Grey, black and white areas count only when the image has no real colour.
/// </summary>
public static class CoverColors
{
    private const int Buckets = 24; // 15° of hue each

    /// <param name="bgra">Pixels, 4 bytes each (blue, green, red, alpha), row after row.</param>
    public static (Rgb Dpi, Rgb Logo) FromPixels(ReadOnlySpan<byte> bgra)
    {
        var weight = new double[Buckets];
        var sum = new double[Buckets, 3];
        double greyR = 0, greyG = 0, greyB = 0, greyN = 0;
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            if (bgra[i + 3] < 128) continue; // transparent (icons)
            double b = bgra[i] / 255.0, g = bgra[i + 1] / 255.0, r = bgra[i + 2] / 255.0;
            var (h, s, v) = ToHsv(r, g, b);
            greyR += r; greyG += g; greyB += b; greyN++;
            if (s < 0.25 || v < 0.2) continue;
            double w = s * s * v; // vivid colours win over washed-out ones
            int k = (int)(h * Buckets) % Buckets;
            weight[k] += w;
            sum[k, 0] += r * w; sum[k, 1] += g * w; sum[k, 2] += b * w;
        }
        if (greyN == 0) return (new Rgb(255, 255, 255), new Rgb(255, 255, 255));

        // smooth over neighbouring hues so a colour split across two buckets still wins
        var score = new double[Buckets];
        for (int k = 0; k < Buckets; k++)
            score[k] = weight[k] + 0.5 * (weight[(k + Buckets - 1) % Buckets] + weight[(k + 1) % Buckets]);
        int first = Array.IndexOf(score, score.Max());
        if (weight.Sum() < greyN * 0.02) // practically no colour: white light
        {
            var grey = Led(greyR / greyN, greyG / greyN, greyB / greyN);
            return (grey, grey);
        }

        int second = -1;
        for (int k = 0; k < Buckets; k++)
        {
            int distance = Math.Min(Math.Abs(k - first), Buckets - Math.Abs(k - first));
            if (distance >= 3 && score[k] >= score[first] * 0.12 && (second < 0 || score[k] > score[second])) second = k;
        }
        var dpi = BucketColor(first);
        return (dpi, second < 0 ? dpi : BucketColor(second));

        Rgb BucketColor(int k)
        {
            // the bucket and its neighbours, as weighted for the score
            double r = 0, g = 0, b = 0, w = 0;
            foreach (var (j, f) in new[] { (k, 1.0), ((k + Buckets - 1) % Buckets, 0.5), ((k + 1) % Buckets, 0.5) })
            {
                r += sum[j, 0] * f; g += sum[j, 1] * f; b += sum[j, 2] * f; w += weight[j] * f;
            }
            return Led(r / w, g / w, b / w);
        }
    }

    /// <summary>Full brightness and a bit more saturation: LEDs show colour, not darkness.</summary>
    private static Rgb Led(double r, double g, double b)
    {
        var (h, s, _) = ToHsv(r, g, b);
        s = s < 0.15 ? 0 : Math.Min(1, s * 1.25);
        return FromHsv(h, s, 1);
    }

    private static (double H, double S, double V) ToHsv(double r, double g, double b)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = d == 0 ? 0 : max == r ? ((g - b) / d + 6) % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h / 6, max == 0 ? 0 : d / max, max);
    }

    private static Rgb FromHsv(double h, double s, double v)
    {
        h = (h % 1 + 1) % 1 * 6;
        int i = (int)h;
        double f = h - i, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
        var (r, g, b) = i switch { 0 => (v, t, p), 1 => (q, v, p), 2 => (p, v, t), 3 => (p, q, v), 4 => (t, p, v), _ => (v, p, q) };
        return new Rgb((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
    }
}

/// <summary>Finds the artwork Steam keeps for an installed game.</summary>
public static class SteamArtwork
{
    /// <summary>Best first: the tall cover, the wide header, the background picture.</summary>
    private static readonly string[] Names = ["library_600x900.jpg", "library_capsule.jpg", "header.jpg", "library_hero.jpg"];

    public static string? Find(string appId)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        if (key?.GetValue("SteamPath") is not string steam) return null;
        return Find(Path.Combine(steam.Replace('/', '\\'), "appcache", "librarycache"), appId);
    }

    /// <summary>Older Steam: librarycache\{id}_library_600x900.jpg; newer: librarycache\{id}\…\library_600x900.jpg.</summary>
    public static string? Find(string libraryCache, string appId)
    {
        if (!Directory.Exists(libraryCache) || appId.Any(c => !char.IsAsciiDigit(c))) return null;
        var folder = Path.Combine(libraryCache, appId);
        foreach (var name in Names)
        {
            var flat = Path.Combine(libraryCache, $"{appId}_{name}");
            if (File.Exists(flat)) return flat;
            if (Directory.Exists(folder) &&
                Directory.EnumerateFiles(folder, name, SearchOption.AllDirectories).FirstOrDefault() is { } nested)
                return nested;
        }
        return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.jpg", SearchOption.AllDirectories).FirstOrDefault() : null;
    }
}
