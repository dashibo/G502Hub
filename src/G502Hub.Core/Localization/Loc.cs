using System.Globalization;
using System.Text;
using System.Text.Json;

namespace G502Hub.Core.Localization;

/// <summary>
/// The app's two languages. German is the source language: every text is written in German
/// in the code and the XAML, and <c>en.json</c> maps it to English. A text without an
/// English entry stays German, so a missing translation never breaks anything.
/// Use it as <c>L("Profil gespeichert")</c> or with placeholders <c>L("{0} Spiele", n)</c>.
/// </summary>
public static class Loc
{
    public const string German = "de", English = "en";

    private static readonly Dictionary<string, string> En = LoadEnglish();

    /// <summary>The language in use: "de" or "en".</summary>
    public static string Language { get; private set; } = German;

    public static bool IsEnglish => Language == English;

    /// <summary>Raised after <see cref="SetLanguage"/> changed the language.</summary>
    public static event Action? Changed;

    /// <summary>The language Windows shows: German for any de-* culture, English otherwise.</summary>
    public static string SystemLanguage =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == German ? German : English;

    /// <summary>"de", "en", or "" / null for the Windows language.</summary>
    public static void SetLanguage(string? code)
    {
        var lang = code switch { German => German, English => English, _ => SystemLanguage };
        if (lang == Language) return;
        Language = lang;
        Changed?.Invoke();
    }

    /// <summary>The text in the current language.</summary>
    public static string L(string german) => Translate(german, Language);

    /// <summary>The text in the current language, with {0}, {1} … filled in.</summary>
    public static string L(string german, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, L(german), args);

    /// <summary>The text in a given language. Leading and trailing spaces are kept, inner
    /// whitespace (line breaks from XAML) does not matter for the lookup.</summary>
    public static string Translate(string german, string language)
    {
        if (language != English || string.IsNullOrWhiteSpace(german)) return german;
        if (En.TryGetValue(german, out var en)) return en;
        var key = Normalize(german);
        if (!En.TryGetValue(key, out en)) return german;
        int lead = german.Length - german.TrimStart().Length, trail = german.Length - german.TrimEnd().Length;
        return german[..lead] + en + german[(german.Length - trail)..];
    }

    /// <summary>True when the text is a known German source text.</summary>
    public static bool IsKnown(string text) => En.ContainsKey(text) || En.ContainsKey(Normalize(text));

    /// <summary>All German texts that have an English entry (for tests).</summary>
    public static IReadOnlyDictionary<string, string> EnglishTable => En;

    public static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        bool space = false;
        foreach (var c in s.Trim())
        {
            if (char.IsWhiteSpace(c)) { space = true; continue; }
            if (space) { sb.Append(' '); space = false; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static Dictionary<string, string> LoadEnglish()
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        using var stream = typeof(Loc).Assembly.GetManifestResourceStream("G502Hub.Core.Localization.en.json");
        if (stream is null) return table;
        var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
        foreach (var (de, en) in raw)
            if (!de.StartsWith("//", StringComparison.Ordinal))
            {
                table[de] = en;                  // exact, keeps line breaks of C# texts
                table.TryAdd(Normalize(de), en); // as XAML delivers it
            }
        return table;
    }
}
