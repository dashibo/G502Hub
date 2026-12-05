using System.Text.Json;

namespace G502Hub.Core.Services;

/// <summary>A GitHub release of G502 Hub.</summary>
/// <param name="ExeUrl">Download of G502Hub.exe, if the release has it.</param>
/// <param name="ShaUrl">Download of G502Hub.exe.sha256 (the checksum the update is checked against).</param>
public sealed record ReleaseInfo(Version Version, string Tag, string PageUrl, string Notes,
    string? ExeUrl, long ExeSize, string? ShaUrl);

/// <summary>Reads GitHub's "latest release" answer and compares versions.</summary>
public static class Releases
{
    public const string ExeName = "G502Hub.exe";
    public const string ShaName = "G502Hub.exe.sha256";

    /// <summary>"v1.2.3", "1.2", "v0.4.0-beta" → version (a suffix is ignored); null if it is none.</summary>
    public static Version? ParseTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var t = tag.Trim().TrimStart('v', 'V');
        int cut = t.IndexOfAny(['-', '+', ' ']);
        if (cut >= 0) t = t[..cut];
        if (!Version.TryParse(t, out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    /// <summary>The release from https://api.github.com/repos/{owner}/{repo}/releases/latest;
    /// null for drafts, pre-releases and tags that are no version.</summary>
    public static ReleaseInfo? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object) return null;
        if (Bool(r, "draft") || Bool(r, "prerelease")) return null;
        var tag = Str(r, "tag_name");
        if (ParseTag(tag) is not { } version) return null;
        string? exe = null, sha = null;
        long size = 0;
        if (r.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            foreach (var a in assets.EnumerateArray())
            {
                var name = Str(a, "name");
                var url = Str(a, "browser_download_url");
                if (string.Equals(name, ExeName, StringComparison.OrdinalIgnoreCase))
                {
                    exe = url;
                    size = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
                }
                else if (string.Equals(name, ShaName, StringComparison.OrdinalIgnoreCase)) sha = url;
            }
        return new ReleaseInfo(version, tag!, Str(r, "html_url") ?? "", Str(r, "body") ?? "", exe, size, sha);
    }

    /// <summary>The hex SHA-256 from a checksum file ("abc123…  G502Hub.exe" or just the hash).</summary>
    public static string? ParseChecksum(string text)
    {
        var first = text.Trim().Split([' ', '\t', '\r', '\n', '*'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return first is { Length: 64 } && first.All(Uri.IsHexDigit) ? first.ToLowerInvariant() : null;
    }

    public static bool IsNewer(Version candidate, Version current) =>
        new Version(candidate.Major, candidate.Minor, Math.Max(0, candidate.Build)) >
        new Version(current.Major, current.Minor, Math.Max(0, current.Build));

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
