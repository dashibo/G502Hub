using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using G502Hub.App.Services;
using G502Hub.Core.Device;
using G502Hub.Core.Onboard;
using G502Hub.Core.Rules;
using Microsoft.Win32;

namespace G502Hub.App.ViewModels;

/// <summary>One rule on the Spiele &amp; Apps page.</summary>
public sealed class RuleItem : ObservableObject
{
    private readonly Action _changed;
    private bool _isActive;

    public RuleItem(AppRule rule, Action changed)
    {
        Rule = rule;
        _changed = changed;
    }

    public AppRule Rule { get; }
    public ObservableCollection<ChoiceItem> Profiles { get; } = [];
    public ObservableCollection<ChoiceItem> Lightings { get; } = [];
    public required ICommand Up { get; init; }
    public required ICommand Down { get; init; }
    public required ICommand Remove { get; init; }

    public string Name
    {
        get => Rule.Name;
        set { Rule.Name = value.Trim(); Raise(nameof(Name)); _changed(); }
    }

    public string Pattern
    {
        get => Rule.Pattern;
        set { Rule.Pattern = value.Trim(); Raise(nameof(Pattern), nameof(Summary)); _changed(); }
    }

    public bool Enabled
    {
        get => Rule.Enabled;
        set { Rule.Enabled = value; Raise(nameof(Enabled)); _changed(); }
    }

    /// <summary>Shown as "auch im Hintergrund": the rule holds while the program runs at all.</summary>
    public bool InBackground
    {
        get => !Rule.OnlyForeground;
        set { Rule.OnlyForeground = !value; Raise(nameof(InBackground)); _changed(); }
    }

    public bool CanRunInBackground => Rule.Kind is AppRule.Program or AppRule.Folder;

    /// <summary>Title and media rules get a text field for what to look for.</summary>
    public bool HasTextField => Rule.Kind is AppRule.Title or AppRule.Media;
    public string TextFieldTip => Rule.Kind == AppRule.Media
        ? "Dieser Text muss in Titel, Künstler oder App vorkommen, z. B. „Spotify“ oder „YouTube“. Leer = bei allen Medien."
        : "Dieser Text muss im Fenstertitel vorkommen (Groß-/Kleinschreibung egal)";

    public string KindText => Rule.Kind switch
    {
        AppRule.Folder => $"SPIELORDNER{(Rule.Store is null ? "" : " · " + Rule.Store.ToUpperInvariant())}",
        AppRule.Title => "FENSTERTITEL ENTHÄLT",
        AppRule.Media => "MEDIEN LAUFEN",
        _ => "PROGRAMM",
    };

    public string Summary => Rule.Kind switch
    {
        AppRule.Folder => $"Gilt für jedes Programm in {Rule.Pattern}",
        AppRule.Title => string.IsNullOrWhiteSpace(Rule.Pattern) ? "Noch kein Text – unten eintragen, z. B. „YouTube“" : $"Gilt, wenn der Titel des vorderen Fensters „{Rule.Pattern}“ enthält",
        AppRule.Media => string.IsNullOrWhiteSpace(Rule.Pattern) ? "Gilt, solange irgendwo Musik oder ein Video läuft (egal welches Fenster vorne ist)"
            : $"Gilt, solange Medien laufen, deren Titel, Künstler oder App „{Rule.Pattern}“ enthält",
        _ => $"Gilt, wenn {Rule.Pattern} im Vordergrund ist",
    };

    /// <summary>This rule holds right now.</summary>
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }
}

/// <summary>Spiele &amp; Apps: rules that switch profile and lighting by the program in front.</summary>
public sealed partial class MainViewModel
{
    private readonly RuleSwitcher _switcher = new();
    private DispatcherTimer? _rulesTimer;
    private ForegroundApp? _lastForeground;
    private List<string>? _running;
    private int _rulesTicks;
    private bool _ruleApplying, _scanning;
    private string _foregroundText = "—", _activeRuleText = "Keine Regel aktiv", _mediaText = "Keine Medien";
    private readonly MediaWatcher _media = new();
    private List<MediaSession> _sessions = [];
    private (Rgb Dpi, Rgb Logo)? _coverColors;
    private string? _coverKey;
    private bool _coverLoading;

    public ObservableCollection<RuleItem> Rules { get; } = [];
    public ObservableCollection<ChoiceItem> RecentApps { get; } = [];
    public ObservableCollection<ChoiceItem> InstalledGames { get; } = [];
    public ObservableCollection<ChoiceItem> DefaultProfileChoices { get; } = [];
    public ICommand AddProgramCommand { get; private set; } = null!;
    public ICommand AddTitleRuleCommand { get; private set; } = null!;
    public ICommand AddMediaRuleCommand { get; private set; } = null!;
    public ICommand ScanGamesCommand { get; private set; } = null!;

    public bool ShowRules => Page == "games";
    public bool NoRules => Rules.Count == 0;
    public string ForegroundText { get => _foregroundText; private set => Set(ref _foregroundText, value); }
    public string ActiveRuleText { get => _activeRuleText; private set => Set(ref _activeRuleText, value); }
    public string MediaText { get => _mediaText; private set => Set(ref _mediaText, value); }

    private string _coverText = "";
    private System.Windows.Media.Brush? _coverDpiBrush, _coverLogoBrush;

    /// <summary>Where the cover colours come from and which they are (shown while "Cover" lights the mouse).</summary>
    public string CoverText { get => _coverText; private set { if (Set(ref _coverText, value)) Raise(nameof(ShowCover)); } }
    public bool ShowCover => CoverText != "";
    public System.Windows.Media.Brush? CoverDpiBrush { get => _coverDpiBrush; private set => Set(ref _coverDpiBrush, value); }
    public System.Windows.Media.Brush? CoverLogoBrush { get => _coverLogoBrush; private set => Set(ref _coverLogoBrush, value); }
    public string GamesHint => _scanning ? "Suche installierte Spiele …"
        : InstalledGames.Count == 0 ? "Keine Spiele von Steam, Epic oder GOG gefunden. Über „Programm wählen …“ geht jedes Spiel."
        : $"{InstalledGames.Count} {(InstalledGames.Count == 1 ? "Spiel" : "Spiele")} gefunden. Ein Klick legt eine Regel an.";

    public bool RulesEnabled
    {
        get => Settings.RulesEnabled;
        set
        {
            Settings.RulesEnabled = value;
            SaveSettings(nameof(RulesEnabled));
            if (!value) _ = ApplyRuleDecisionAsync(_switcher.End()); // gives back profile and lighting
            else _switcher.Reset();
            foreach (var r in Rules) r.IsActive = false;
            ActiveRuleText = value ? "Keine Regel aktiv" : "Automatik aus";
        }
    }

    private void InitGames()
    {
        _switcher.DefaultProfile = Settings.RulesDefaultProfile;
        foreach (var rule in Settings.Rules) Rules.Add(MakeRuleItem(rule));
        Rules.CollectionChanged += (_, _) => Raise(nameof(NoRules));
        RebuildProfileChoices();

        AddProgramCommand = new RelayCommand(() =>
        {
            var dlg = new OpenFileDialog { Filter = "Programme (*.exe)|*.exe", Title = "Programm oder Spiel wählen" };
            if (dlg.ShowDialog() == true) AddRule(AppRule.Program, Path.GetFileName(dlg.FileName), ForegroundWatcher.DisplayName(dlg.FileName));
        });
        AddTitleRuleCommand = new RelayCommand(() => AddRule(AppRule.Title, "", "Fenstertitel"));
        AddMediaRuleCommand = new RelayCommand(() => AddRule(AppRule.Media, "", "Medien"));
        ScanGamesCommand = new AsyncCommand(_ => ScanGamesAsync(), ShowError);

        _rulesTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _rulesTimer.Tick += OnRulesTick;
        _rulesTimer.Start();
        _ = ScanGamesAsync();
    }

    private RuleItem MakeRuleItem(AppRule rule)
    {
        RuleItem item = null!;
        item = new RuleItem(rule, SaveRules)
        {
            Up = new RelayCommand(_ => MoveRule(item, -1), _ => Rules.IndexOf(item) > 0),
            Down = new RelayCommand(_ => MoveRule(item, +1), _ => Rules.IndexOf(item) < Rules.Count - 1),
            Remove = new RelayCommand(() =>
            {
                Rules.Remove(item);
                SaveRules();
                SetStatus($"Regel „{rule.Name}“ entfernt.", "ok");
            }),
        };
        foreach (var (id, label, tip) in new[]
                 {
                     (AppRule.KeepLighting, "Nicht ändern", "Die Beleuchtung bleibt, wie du sie unter LIGHTSYNC eingestellt hast"),
                     ("", "Aus Profil", "Die im Profil gespeicherte Beleuchtung, ohne Live-Effekt"),
                     ("screen", "Bildschirm", "Live: die Farben deines Bildschirms (gut für Spiele und Filme)"),
                     ("audio", "Audio", "Live: reagiert auf den Ton"),
                     ("wave", "Farbwelle", "Live: ein Regenbogen läuft über die Maus"),
                     ("dpi", "DPI-Farben", "Live: die Farbe zeigt die DPI-Stufe"),
                     ("cover", "Cover", "Farben aus dem Cover: Steam-Bild des Spiels, bei Medien-Regeln das Album- oder Video-Cover, sonst das Programmsymbol"),
                 })
        {
            var value = id;
            item.Lightings.Add(new ChoiceItem(label, value, new RelayCommand(() =>
            {
                rule.Lighting = value;
                foreach (var l in item.Lightings) l.IsSelected = (string)l.Value == value;
                SaveRules();
            })) { Tooltip = tip, IsSelected = rule.Lighting == value });
        }
        FillProfileChoices(item);
        return item;
    }

    private void FillProfileChoices(RuleItem item)
    {
        item.Profiles.Clear();
        var rule = item.Rule;
        for (int n = 0; n <= 5; n++)
        {
            int number = n;
            var slot = Slots.FirstOrDefault(s => s.Number == n);
            string label = n == 0 ? "Wie vorher" : slot is null || slot.Name == $"Profil {n}" ? $"Profil {n}" : $"{n} · {slot.Name}";
            string tip = n == 0 ? "Das Profil nicht wechseln: es bleibt das, was vor der Regel aktiv war"
                : $"Zu Profil {n} wechseln, solange die Regel gilt" + (slot is null ? "" : $" ({slot.Info})");
            item.Profiles.Add(new ChoiceItem(label, n, new RelayCommand(() =>
            {
                rule.Profile = number;
                foreach (var p in item.Profiles) p.IsSelected = (int)p.Value == number;
                SaveRules();
            })) { Tooltip = tip, IsSelected = rule.Profile == n });
        }
    }

    /// <summary>Slot names show up in the profile choices; called after the slots were loaded.</summary>
    private void RebuildProfileChoices()
    {
        foreach (var r in Rules) FillProfileChoices(r);
        DefaultProfileChoices.Clear();
        for (int n = 0; n <= 5; n++)
        {
            int number = n;
            var slot = Slots.FirstOrDefault(s => s.Number == n);
            string label = n == 0 ? "Das von vorher" : slot is null || slot.Name == $"Profil {n}" ? $"Profil {n}" : $"{n} · {slot.Name}";
            DefaultProfileChoices.Add(new ChoiceItem(label, n, new RelayCommand(() =>
            {
                Settings.RulesDefaultProfile = number;
                _switcher.DefaultProfile = number;
                foreach (var c in DefaultProfileChoices) c.IsSelected = (int)c.Value == number;
                SaveSettings(nameof(DefaultProfileChoices));
            }))
            {
                Tooltip = n == 0 ? "Zurück zu dem Profil, das aktiv war, bevor eine Regel gegriffen hat" : $"Immer zu Profil {n} zurück, wenn keine Regel mehr gilt",
                IsSelected = Settings.RulesDefaultProfile == n,
            });
        }
    }

    private void AddRule(string kind, string pattern, string name, string? store = null, string? steamAppId = null)
    {
        var existing = Rules.FirstOrDefault(r => r.Rule.Kind == kind && pattern != "" && r.Rule.Pattern.Equals(pattern, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            Page = "games";
            SetStatus($"Für „{existing.Name}“ gibt es schon eine Regel (rechts).", "warn");
            return;
        }
        var rule = new AppRule { Kind = kind, Pattern = pattern, Name = name, Store = store, SteamAppId = steamAppId };
        Settings.Rules.Add(rule);
        Rules.Add(MakeRuleItem(rule));
        SaveRules();
        SetStatus($"Regel „{name}“ angelegt. Rechts wählen, welches Profil und welche Beleuchtung gelten sollen.", "ok");
    }

    private void MoveRule(RuleItem item, int delta)
    {
        int i = Rules.IndexOf(item), j = i + delta;
        if (j < 0 || j >= Rules.Count) return;
        Rules.Move(i, j);
        SaveRules();
    }

    private void SaveRules()
    {
        Settings.Rules = Rules.Select(r => r.Rule).ToList();
        SaveSettings(nameof(Rules));
    }

    private async Task ScanGamesAsync()
    {
        _scanning = true;
        Raise(nameof(GamesHint));
        try
        {
            var games = await Task.Run(GameScanner.Scan);
            InstalledGames.Clear();
            foreach (var g in games)
            {
                var game = g;
                InstalledGames.Add(new ChoiceItem($"{g.Name}  ·  {g.Store}", g,
                    new RelayCommand(() => AddRule(AppRule.Folder, game.Folder, game.Name, game.Store, game.SteamAppId)))
                { Tooltip = $"{g.Folder}\nRegel für dieses Spiel anlegen: gilt für jedes Programm in diesem Ordner" });
            }
        }
        finally
        {
            _scanning = false;
            Raise(nameof(GamesHint));
        }
    }

    private void NoteRecent(ForegroundApp app)
    {
        if (RecentApps.FirstOrDefault() is { } first && ((RecentApp)first.Value).ExePath.Equals(app.ExePath, StringComparison.OrdinalIgnoreCase)) return;
        var old = RecentApps.FirstOrDefault(c => ((RecentApp)c.Value).ExePath.Equals(app.ExePath, StringComparison.OrdinalIgnoreCase));
        if (old is not null) { RecentApps.Move(RecentApps.IndexOf(old), 0); return; }
        var recent = new RecentApp(app.ExePath, ForegroundWatcher.DisplayName(app.ExePath), app.Title);
        RecentApps.Insert(0, new ChoiceItem($"{recent.Name}  ·  {Path.GetFileName(app.ExePath)}", recent,
            new RelayCommand(() => AddRule(AppRule.Program, Path.GetFileName(recent.ExePath), recent.Name)))
        { Tooltip = $"{recent.ExePath}\nRegel für dieses Programm anlegen" });
        while (RecentApps.Count > 8) RecentApps.RemoveAt(RecentApps.Count - 1);
    }

    private int CurrentSlotNumber => RomActive ? 0 : Slots.FirstOrDefault(s => s.Sector == _currentSector)?.Number ?? 0;

    private async void OnRulesTick(object? sender, EventArgs e)
    {
        var fg = ForegroundWatcher.Current();
        if (fg is { } now)
        {
            _lastForeground = now;
            NoteRecent(now);
            ForegroundText = $"{ForegroundWatcher.DisplayName(now.ExePath)} ({Path.GetFileName(now.ExePath)})";
        }

        // media sessions: every second
        if (_rulesTicks % 2 == 0)
        {
            _sessions = await _media.SessionsAsync();
            var current = _sessions.FirstOrDefault(m => m.State.Playing);
            MediaText = current is null ? "Keine Medien" : $"{current.State.Text} ({current.State.App})";
        }
        var mediaStates = _sessions.Select(m => m.State).ToList();

        if (!Settings.RulesEnabled || _ruleApplying)
        {
            _rulesTicks++;
            UpdateCover(null, null);
            return;
        }

        // programs running in the background are only looked up if a rule needs them (every 2 s)
        if (Settings.Rules.Any(r => r.Enabled && !r.OnlyForeground))
        {
            if (_rulesTicks % 4 == 0) _running = await Task.Run(ForegroundWatcher.RunningPaths);
        }
        else _running = null;
        _rulesTicks++;

        // While G502 Hub itself is in front, the rule of the program before keeps holding
        var rule = RuleEngine.Find(Settings.Rules, _lastForeground, _running, mediaStates, out var playing);
        UpdateCover(rule, playing);
        foreach (var r in Rules) r.IsActive = ReferenceEquals(r.Rule, rule);
        ActiveRuleText = rule is null ? "Keine Regel aktiv" : $"Aktiv: {rule.Name}";

        // wait for a moment without saving or loading; the change is applied then
        if (!IsConnected || IsBusy || _saving || IsDirty || CurrentSlotNumber == 0) return;
        var decision = _switcher.Update(rule, CurrentSlotNumber);
        if (decision is not null) await ApplyRuleDecisionAsync(decision);
    }

    /// <summary>
    /// Keeps the colours for the "Cover" live effect up to date: for a rule with cover lighting
    /// the game's Steam picture, the playing media's cover or the program's icon; for the
    /// effect chosen under LIGHTSYNC the cover of whatever plays.
    /// </summary>
    private async void UpdateCover(AppRule? rule, MediaState? playing)
    {
        if (EffectiveLive != "cover")
        {
            CoverText = "";
            _coverKey = null;
            return;
        }
        if (_coverLoading) return;
        string? key = null, source = "";
        Func<Task<(Rgb, Rgb)?>>? load = null;
        MediaSession? session = null;
        if (_liveOverride == "cover" && rule is not null)
        {
            if (rule.Kind == AppRule.Media) session = _sessions.FirstOrDefault(m => ReferenceEquals(m.State, playing));
            else if (rule.SteamAppId is { } id && SteamArtwork.Find(id) is { } art)
            {
                key = "file:" + art;
                source = "Steam-Bild von " + rule.Name;
                load = () => Task.Run(() => CoverImage.FromFile(art));
            }
            else if (_lastForeground is { } fg)
            {
                var exe = fg.ExePath;
                key = "icon:" + exe;
                source = "Symbol von " + System.IO.Path.GetFileName(exe);
                load = () => Task.Run(() => CoverImage.FromProgramIcon(exe));
            }
        }
        else session = _sessions.FirstOrDefault(m => m.State.Playing) ?? _sessions.FirstOrDefault();

        if (session is not null)
        {
            key = "media:" + session.Key;
            source = "Cover von " + (session.State.Text is { Length: > 0 } t ? t : session.State.App);
            load = async () =>
            {
                var stream = await session.OpenCover();
                if (stream is null) return null;
                using (stream) return await Task.Run(() => CoverImage.FromStream(stream));
            };
        }
        if (key == _coverKey) return;
        _coverKey = key;
        if (load is null)
        {
            _coverColors = null;
            CoverText = "Kein Cover gefunden – die Maus zeigt deine Farbe aus LIGHTSYNC.";
            return;
        }
        _coverLoading = true;
        try { _coverColors = await load(); }
        catch (Exception) { _coverColors = null; }
        finally { _coverLoading = false; }
        if (_coverColors is { } c)
        {
            CoverText = $"{source}: #{c.Dpi.R:X2}{c.Dpi.G:X2}{c.Dpi.B:X2} (DPI-Leiste) · #{c.Logo.R:X2}{c.Logo.G:X2}{c.Logo.B:X2} (Logo)";
            CoverDpiBrush = BrushOf(c.Dpi);
            CoverLogoBrush = BrushOf(c.Logo);
        }
        else CoverText = $"{source}: kein Bild lesbar – die Maus zeigt deine Farbe aus LIGHTSYNC.";
    }

    private async Task ApplyRuleDecisionAsync(RuleDecision decision)
    {
        _ruleApplying = true;
        try
        {
            bool switched = false;
            if (decision.Profile is int number && number != CurrentSlotNumber && IsConnected && !RomActive &&
                Slots.FirstOrDefault(s => s.Number == number) is { IsValid: true } slot)
            {
                _stateVersion++;
                await _session.RunAsync(d => { d.SetCurrentProfile(slot.Sector); return true; });
                _ignoreProfileEventsUntil = Environment.TickCount64 + 1500;
                _profilePopupPending = true;
                await RefreshAsync();
                switched = true;
            }
            await SetLiveOverrideAsync(decision.Lighting, decision.Rule?.Name);
            if (decision.Rule is { } r)
                SetStatus($"Regel „{r.Name}“ greift" + (switched ? $": Profil {CurrentSlotNumber}." : "."), "ok");
            else if (switched && decision.Profile is int back)
                SetStatus($"Keine Regel mehr aktiv – zurück zu Profil {back}.", "ok");
        }
        catch (Exception ex) { ShowError(ex); }
        finally { _ruleApplying = false; }
    }
}
