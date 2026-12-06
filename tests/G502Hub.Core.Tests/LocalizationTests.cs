using System.Text.RegularExpressions;
using G502Hub.Core.Localization;

namespace G502Hub.Core.Tests;

public partial class LocalizationTests
{
    // These tests never call Loc.SetLanguage: the language is global and other tests check German texts.

    [Fact]
    public void GermanIsReturnedUnchanged() =>
        Assert.Equal("Profil gespeichert", Loc.Translate("Profil gespeichert", Loc.German));

    [Fact]
    public void UnknownTextStaysGerman() =>
        Assert.Equal("Gibt es nicht 12345", Loc.Translate("Gibt es nicht 12345", Loc.English));

    [Fact]
    public void LookupIgnoresXamlWhitespaceButKeepsOuterSpaces()
    {
        var (de, en) = Loc.EnglishTable.First(p => p.Key.Contains(' ') && !p.Key.Contains('\n'));
        var spaced = " " + de.Replace(" ", "\n        ") + " ";
        Assert.Equal(" " + en + " ", Loc.Translate(spaced, Loc.English));
    }

    [Fact]
    public void PlaceholdersMatch()
    {
        var bad = Loc.EnglishTable
            .Where(p => Placeholders(p.Key) != Placeholders(p.Value))
            .Select(p => $"{p.Key} → {p.Value}")
            .ToList();
        Assert.True(bad.Count == 0, "Placeholders differ:\n" + string.Join("\n", bad));
    }

    /// <summary>Every German text in the XAML and every literal passed to L(…) has an English entry.</summary>
    [Fact]
    public void EveryTextHasAnEnglishEntry()
    {
        var root = RepoRoot();
        var missing = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", "G502Hub.App"), "*.xaml", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") ||
                file.EndsWith("App.xaml", StringComparison.Ordinal) || file.Contains("Theme")) continue;
            var xaml = Comment().Replace(File.ReadAllText(file), "");
            var texts = XamlAttribute().Matches(xaml).Select(m => m.Groups[1].Value)
                .Concat(XamlElementText().Matches(xaml).Select(m => m.Groups[1].Value));
            foreach (var raw in texts)
            {
                var text = Loc.Normalize(System.Net.WebUtility.HtmlDecode(raw));
                if (text.Length == 0 || text.StartsWith('{') || !text.Any(char.IsLetter) || PathData().IsMatch(text)) continue;
                if (!Loc.IsKnown(text)) missing.Add($"{Path.GetFileName(file)}: {text}");
            }
        }

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") ||
                file.EndsWith("Loc.cs", StringComparison.Ordinal)) continue;
            // a text glued together with + is checked at run time only (the regex sees just its first part)
            foreach (Match m in LiteralCall().Matches(File.ReadAllText(file)))
            {
                var text = Regex.Unescape(m.Groups[1].Value);
                if (text.Any(char.IsLetter) && !Loc.IsKnown(text)) missing.Add($"{Path.GetFileName(file)}: {text}");
            }
        }

        Assert.True(missing.Count == 0, $"{missing.Count} texts without English:\n" + string.Join("\n", missing));
    }

    private static string Placeholders(string s) =>
        string.Join(",", Regex.Matches(s, @"\{(\d+)[^}]*\}").Select(m => m.Groups[1].Value).Distinct().Order());

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "G502Hub.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("G502Hub.slnx not found above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"\s(?:Text|Content|ToolTip|Header|Title|AutomationProperties\.Name|AutomationProperties\.HelpText)=""([^""]*)""")]
    private static partial Regex XamlAttribute();

    [GeneratedRegex(@">([^<>]+)<")]
    private static partial Regex XamlElementText();

    [GeneratedRegex(@"^[MmLlHhVvCcSsQqTtAaZz0-9\s.,\-]+$")]
    private static partial Regex PathData();

    // L("…") and L("…", args) with a single literal; verbatim and interpolated strings are not used with L
    [GeneratedRegex(@"(?<![\w.])L\(""((?:[^""\\]|\\.)*)""\s*[,)]")]
    private static partial Regex LiteralCall();
}
