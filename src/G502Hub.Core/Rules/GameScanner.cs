using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace G502Hub.Core.Rules;

/// <summary>An installed game: every program inside <see cref="Folder"/> belongs to it.</summary>
public sealed record InstalledGame(string Name, string Folder, string Store, string? SteamAppId = null);

/// <summary>Finds games installed with Steam, the Epic Games Launcher and GOG Galaxy.</summary>
public static partial class GameScanner
{
    /// <summary>Steam apps that are tools, not games.</summary>
    private static readonly HashSet<string> SteamTools = ["228980", "1070560", "1391110", "1628350", "1493710", "961940", "1826330"];

    public static List<InstalledGame> Scan()
    {
        var games = new List<InstalledGame>();
        void Try(Func<IEnumerable<InstalledGame>> source)
        {
            try { games.AddRange(source()); }
            catch (Exception) { /* a store that is not installed or unreadable is skipped */ }
        }
        Try(ScanSteam);
        Try(ScanEpic);
        Try(ScanGog);
        return games
            .Where(g => Directory.Exists(g.Folder))
            .DistinctBy(g => g.Folder.TrimEnd('\\').ToLowerInvariant())
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // ---------------------------------------------------------------- Steam

    private static IEnumerable<InstalledGame> ScanSteam()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        if (key?.GetValue("SteamPath") is not string steam) yield break;
        steam = steam.Replace('/', '\\');
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        var libraries = File.Exists(vdf) ? ParseSteamLibraries(File.ReadAllText(vdf)) : [];
        if (libraries.Count == 0) libraries.Add(steam);
        foreach (var lib in libraries)
        {
            var apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                var m = ParseSteamManifest(File.ReadAllText(acf));
                if (m is null || SteamTools.Contains(m.Value.AppId) || IsSteamTool(m.Value.Name)) continue;
                yield return new InstalledGame(m.Value.Name, Path.Combine(apps, "common", m.Value.InstallDir), "Steam", m.Value.AppId);
            }
        }
    }

    private static bool IsSteamTool(string name) =>
        name.Contains("Redistributable", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Proton", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase);

    /// <summary>Library folders from steamapps\libraryfolders.vdf.</summary>
    public static List<string> ParseSteamLibraries(string vdf) =>
        VdfPath().Matches(vdf).Select(m => Unescape(m.Groups[1].Value)).ToList();

    /// <summary>appid, name and installdir from a steamapps\appmanifest_*.acf.</summary>
    public static (string AppId, string Name, string InstallDir)? ParseSteamManifest(string acf)
    {
        string? Get(string field) => Regex.Match(acf, $"\"{field}\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase) is { Success: true } m
            ? Unescape(m.Groups[1].Value) : null;
        var (id, name, dir) = (Get("appid"), Get("name"), Get("installdir"));
        return id is null || name is null || string.IsNullOrEmpty(dir) ? null : (id, name, dir);
    }

    private static string Unescape(string s) => s.Replace("\\\\", "\\").Replace("\\\"", "\"");

    [GeneratedRegex("\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase)]
    private static partial Regex VdfPath();

    // ---------------------------------------------------------------- Epic

    private static IEnumerable<InstalledGame> ScanEpic()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(dir)) yield break;
        foreach (var item in Directory.EnumerateFiles(dir, "*.item"))
            if (ParseEpicManifest(File.ReadAllText(item)) is { } game) yield return game;
    }

    /// <summary>A game from an Epic launcher manifest (*.item); null for plug-ins and apps.</summary>
    public static InstalledGame? ParseEpicManifest(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string? Str(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var name = Str("DisplayName");
        var folder = Str("InstallLocation");
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(folder)) return null;
        if (root.TryGetProperty("AppCategories", out var cats) && cats.ValueKind == JsonValueKind.Array &&
            !cats.EnumerateArray().Any(c => c.GetString() == "games")) return null;
        return new InstalledGame(name, folder.Replace('/', '\\'), "Epic");
    }

    // ---------------------------------------------------------------- GOG

    private static IEnumerable<InstalledGame> ScanGog()
    {
        using var games = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
        if (games is null) yield break;
        foreach (var id in games.GetSubKeyNames())
        {
            using var g = games.OpenSubKey(id);
            if (g?.GetValue("gameName") is string name && g.GetValue("path") is string path)
                yield return new InstalledGame(name, path, "GOG");
        }
    }
}
