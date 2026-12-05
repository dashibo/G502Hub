namespace G502Hub.Core.Rules;

/// <summary>
/// "When this program (or game folder, or window title) is in front, use profile N and this
/// lighting." Stored in the app settings; the order of the list is the priority.
/// </summary>
public sealed class AppRule
{
    public const string Program = "program", Folder = "folder", Title = "title", Media = "media";

    /// <summary>Lighting value meaning "leave the lighting as the user set it".</summary>
    public const string KeepLighting = "keep";

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";

    /// <summary><see cref="Program"/> (file name such as cs2.exe), <see cref="Folder"/> (every
    /// program inside a game's install folder), <see cref="Title"/> (window title contains) or
    /// <see cref="Media"/> (music or video plays whose title, artist or app contains the pattern;
    /// an empty pattern means any).</summary>
    public string Kind { get; set; } = Program;
    public string Pattern { get; set; } = "";

    /// <summary>Where a game rule came from (Steam, Epic, GOG), only for display.</summary>
    public string? Store { get; set; }

    /// <summary>Steam app id of a game rule, to find its artwork for cover colours.</summary>
    public string? SteamAppId { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>false: the rule also holds while the program runs in the background.</summary>
    public bool OnlyForeground { get; set; } = true;

    /// <summary>Profile slot 1–5, or 0 to leave the profile alone.</summary>
    public int Profile { get; set; }

    /// <summary><see cref="KeepLighting"/>, "" (the lighting saved in the profile, no live effect)
    /// or a live effect id (screen, audio, wave, dpi, cover).</summary>
    public string Lighting { get; set; } = KeepLighting;

    /// <summary>Changes whenever something that decides what the rule does changes.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Signature => $"{Id}|{Profile}|{Lighting}";

    public AppRule Clone() => (AppRule)MemberwiseClone();
}

/// <summary>The window in front: path of its program and its title.</summary>
public readonly record struct ForegroundApp(string ExePath, string Title);

/// <summary>A media session Windows knows about (Spotify, a browser tab, VLC …).</summary>
public sealed record MediaState(string App, string Title, string Artist, bool Playing)
{
    public string Text => string.Join(" – ", new[] { Title, Artist }.Where(t => !string.IsNullOrWhiteSpace(t)));

    public bool Matches(string pattern) => Playing && (pattern.Trim().Length == 0 ||
        $"{Title}\n{Artist}\n{App}".Contains(pattern.Trim(), StringComparison.OrdinalIgnoreCase));
}

public static class RuleEngine
{
    /// <summary>Does the rule match a program (and, for title rules, a window title)?</summary>
    public static bool Matches(AppRule rule, string exePath, string? title)
    {
        var pattern = rule.Pattern.Trim();
        if (pattern.Length == 0) return false;
        switch (rule.Kind)
        {
            case AppRule.Program:
                var file = Path.GetFileName(exePath);
                if (!pattern.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) pattern += ".exe";
                return file.Equals(pattern, StringComparison.OrdinalIgnoreCase);
            case AppRule.Folder:
                var folder = pattern.TrimEnd('\\', '/') + "\\";
                return exePath.Replace('/', '\\').StartsWith(folder.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);
            case AppRule.Title:
                return title is not null && title.Contains(pattern, StringComparison.OrdinalIgnoreCase);
            default:
                return false;
        }
    }

    /// <summary>
    /// The first enabled rule that holds: its program is in front, or (for rules that allow it)
    /// running anywhere. <paramref name="running"/> are the paths of all running programs.
    /// </summary>
    public static AppRule? Find(IReadOnlyList<AppRule> rules, ForegroundApp? foreground,
        IReadOnlyCollection<string>? running = null, IReadOnlyCollection<MediaState>? media = null) =>
        Find(rules, foreground, running, media, out _);

    /// <param name="playing">For a media rule: the media session that made it hold.</param>
    public static AppRule? Find(IReadOnlyList<AppRule> rules, ForegroundApp? foreground,
        IReadOnlyCollection<string>? running, IReadOnlyCollection<MediaState>? media, out MediaState? playing)
    {
        playing = null;
        foreach (var rule in rules)
        {
            if (!rule.Enabled) continue;
            if (rule.Kind == AppRule.Media)
            {
                playing = media?.FirstOrDefault(m => m.Matches(rule.Pattern));
                if (playing is not null) return rule;
                continue;
            }
            if (foreground is { } fg && Matches(rule, fg.ExePath, fg.Title)) return rule;
            if (!rule.OnlyForeground && rule.Kind != AppRule.Title && running is not null &&
                running.Any(p => Matches(rule, p, null))) return rule;
        }
        return null;
    }
}

/// <summary>What to do after the matching rule changed. Null fields: leave as it is.</summary>
/// <param name="Profile">Profile slot 1–5 to switch to.</param>
/// <param name="Lighting">Live effect to use instead of the user's own; null = the user's own.</param>
public sealed record RuleDecision(AppRule? Rule, int? Profile, string? Lighting);

/// <summary>
/// Turns "which rule holds now" into profile and lighting changes. It acts only when the rule
/// changes, so a profile chosen by hand (G9) while a rule holds is left alone. When the last rule
/// ends, the profile from before comes back, or the fixed <see cref="DefaultProfile"/>.
/// </summary>
public sealed class RuleSwitcher
{
    private string? _signature;
    private bool _started;
    private int? _before;

    /// <summary>Slot used when no rule holds; 0 = the profile that was active before the rule.</summary>
    public int DefaultProfile { get; set; }

    /// <summary>The profile that will come back when no rule holds any more.</summary>
    public int? ProfileBefore => _before;

    /// <summary>Forget the state, e.g. when rules are switched off (call <see cref="End"/> first).</summary>
    public void Reset()
    {
        _signature = null;
        _started = false;
        _before = null;
    }

    /// <param name="rule">The rule that holds now, or null.</param>
    /// <param name="currentProfile">Slot 1–5 active in the mouse now (0 = unknown).</param>
    /// <returns>null when nothing changed.</returns>
    public RuleDecision? Update(AppRule? rule, int currentProfile)
    {
        var signature = rule?.Signature;
        if (_started && signature == _signature) return null;
        bool wasActive = _signature is not null;
        _started = true;
        _signature = signature;

        if (rule is null)
        {
            if (!wasActive) return new RuleDecision(null, null, null); // start-up: nothing to undo
            int? back = DefaultProfile is >= 1 and <= 5 ? DefaultProfile : _before;
            _before = null;
            return new RuleDecision(null, back, null);
        }

        if (!wasActive && currentProfile > 0) _before = currentProfile;
        int? profile = rule.Profile is >= 1 and <= 5 ? rule.Profile
            : wasActive ? (DefaultProfile is >= 1 and <= 5 ? DefaultProfile : _before) // the previous rule's profile ends
            : null;
        string? lighting = rule.Lighting == AppRule.KeepLighting ? null : rule.Lighting;
        return new RuleDecision(rule, profile, lighting);
    }

    /// <summary>Rules were switched off: what restores the state from before.</summary>
    public RuleDecision End()
    {
        bool wasActive = _signature is not null;
        int? back = wasActive ? (DefaultProfile is >= 1 and <= 5 ? DefaultProfile : _before) : null;
        Reset();
        return new RuleDecision(null, back, null);
    }
}
