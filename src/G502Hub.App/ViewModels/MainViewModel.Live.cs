using System.Collections.ObjectModel;
using System.Windows.Input;
using G502Hub.App.Services;
using G502Hub.Core.Onboard;

namespace G502Hub.App.ViewModels;

/// <summary>What the on-screen popup shows (DPI level or profile).</summary>
public sealed record OsdInfo(string Title, string Subtitle, int Index, int Count, Rgb Accent);

public sealed partial class MainViewModel
{
    private LiveLighting? _live;
    private string _liveStatus = "";

    public ObservableCollection<ChoiceItem> ScreenAreasDpi { get; } = [];
    public ObservableCollection<ChoiceItem> ScreenAreasLogo { get; } = [];
    public ObservableCollection<ChoiceItem> AudioModes { get; } = [];
    public ICommand LiveOffCommand { get; private set; } = null!;

    /// <summary>Raised when the popup should appear (G7/G8, G9).</summary>
    public event Action<OsdInfo>? OsdRequested;

    public string LiveEffect => Settings.LiveEffect;
    public bool IsLiveActive => Settings.LiveEffect != "";
    public bool ShowScreenOptions => Settings.LiveEffect == "screen";
    public bool ShowAudioOptions => Settings.LiveEffect == "audio";
    public string LiveStatus { get => _liveStatus; private set => Set(ref _liveStatus, value); }

    public int LiveBrightness
    {
        get => Settings.LiveBrightness;
        set
        {
            Settings.LiveBrightness = Math.Clamp(value, 5, 100);
            if (_live is not null) _live.Brightness = Settings.LiveBrightness;
            SaveSettings(nameof(LiveBrightness));
        }
    }

    private void InitLive()
    {
        _live = new LiveLighting(_session) { Brightness = Settings.LiveBrightness };
        _live.Failed += msg => _ui.BeginInvoke(() => LiveStatus = L("Live-Effekt angehalten: {0}", msg));
        LiveOffCommand = new RelayCommand(() => _ = SetLiveEffectAsync(""));
        // built once: labels and tooltips are German source texts, translated when shown (Localized)

        foreach (var (id, label, tip) in new[]
                 {
                     ("screen", "Bildschirm-Sampler", "Die Maus leuchtet in den Farben deines Bildschirms (Film, Video, Spiel)"),
                     ("audio", "Audio-Visualizer", "Die Maus reagiert auf den Ton, der gerade läuft"),
                     ("wave", "Farbwelle", "Ein Regenbogen läuft von der DPI-Leiste zum Logo"),
                     ("dpi", "DPI-Farben", "Die Farbe zeigt die DPI-Stufe: blau = langsam … rot = schnell"),
                     ("cover", "Cover-Farben", "Die Farben des Album- oder Video-Covers, das gerade läuft (Spotify, Browser, Media Player …)"),
                 })
            LiveEffects.Add(new ChoiceItem(label, id, new RelayCommand(() => _ = SetLiveEffectAsync(id))) { Tooltip = tip, Localized = true });

        (string Id, string Label)[] areas =
        [
            ("whole", "Ganzer Bildschirm"), ("center", "Mitte (Video)"), ("left", "Linker Rand"),
            ("right", "Rechter Rand"), ("top", "Oberer Rand"), ("bottom", "Unterer Rand"),
        ];
        foreach (var (id, label) in areas)
        {
            ScreenAreasDpi.Add(new ChoiceItem(label, id, new RelayCommand(() => SetScreenArea(dpi: true, id))) { Tooltip = "Diesen Bildschirmbereich auf der DPI-Leiste zeigen", Localized = true });
            ScreenAreasLogo.Add(new ChoiceItem(label, id, new RelayCommand(() => SetScreenArea(dpi: false, id))) { Tooltip = "Diesen Bildschirmbereich auf dem Logo zeigen", Localized = true });
        }
        foreach (var (id, label, tip) in new[]
                 {
                     ("pulse", "Puls", "Eine Farbe (die gewählte Farbe unter AUF DER MAUS), Helligkeit folgt der Lautstärke"),
                     ("spectrum", "Spektrum", "Bass auf dem Logo, Mitten und Höhen auf der DPI-Leiste"),
                     ("rainbow", "Regenbogen-Beats", "Bei jedem Beat springt die Farbe weiter"),
                 })
            AudioModes.Add(new ChoiceItem(label, id, new RelayCommand(() => SetAudioMode(id))) { Tooltip = tip, Localized = true });
        RefreshLiveChoices();
    }

    private void RefreshLiveChoices()
    {
        foreach (var l in LiveEffects) { l.IsSelected = (string)l.Value == Settings.LiveEffect; l.IsEnabled = true; }
        foreach (var a in ScreenAreasDpi) a.IsSelected = (string)a.Value == Settings.ScreenAreaDpi;
        foreach (var a in ScreenAreasLogo) a.IsSelected = (string)a.Value == Settings.ScreenAreaLogo;
        foreach (var a in AudioModes) a.IsSelected = (string)a.Value == Settings.AudioMode;
        Raise(nameof(LiveEffect), nameof(IsLiveActive), nameof(ShowScreenOptions), nameof(ShowAudioOptions));
    }

    private void SetScreenArea(bool dpi, string id)
    {
        if (dpi) Settings.ScreenAreaDpi = id; else Settings.ScreenAreaLogo = id;
        SaveSettings(nameof(LiveEffect));
        RefreshLiveChoices();
        if (Settings.LiveEffect == "screen") _ = StartLiveAsync();
    }

    private void SetAudioMode(string id)
    {
        Settings.AudioMode = id;
        SaveSettings(nameof(LiveEffect));
        RefreshLiveChoices();
        if (Settings.LiveEffect == "audio") _ = StartLiveAsync();
    }

    public async Task SetLiveEffectAsync(string effect)
    {
        _liveOverride = null; // a choice by hand wins over a rule until the rule changes
        Settings.LiveEffect = effect;
        SaveSettings(nameof(LiveEffect));
        RefreshLiveChoices();
        if (effect == "") { LiveStatus = ""; await _live!.StopAsync(); }
        else await StartLiveAsync();
    }

    /// <summary>(Re)start the chosen live effect, e.g. after connecting.</summary>
    private async Task StartLiveAsync()
    {
        if (_live is null || EffectiveLive == "" || !IsConnected) return;
        var effect = EffectiveLive;
        var color = Rgb.Parse(ColorHex);
        Func<ILiveSource> create = effect switch
        {
            "screen" => () => new ScreenSource(Settings.ScreenAreaDpi, Settings.ScreenAreaLogo),
            "audio" => () => new AudioSource(Settings.AudioMode, color),
            "wave" => () => new WaveSource(),
            "cover" => () => new CoverSource(() => _coverColors, color),
            _ => () => new DpiColorSource(() => _currentDpiIndex),
        };
        LiveStatus = _liveOverride is not null
            ? L("Live-Effekt von der Regel „{0}“. Deine eigene Wahl kommt zurück, wenn die Regel endet.", _liveOverrideBy)
            : L("Live-Effekt läuft. Die gespeicherte Beleuchtung kommt zurück, sobald er aus ist oder die App beendet wird.");
        await _live.StartAsync(effect, create);
    }

    private string? _liveOverride, _liveOverrideBy;

    /// <summary>The live effect that runs: a rule's choice, else the user's own.</summary>
    private string EffectiveLive => _liveOverride ?? Settings.LiveEffect;

    /// <summary>A rule sets the lighting ("" = the lighting saved in the profile) or gives it back (null).</summary>
    private async Task SetLiveOverrideAsync(string? effect, string? ruleName)
    {
        var before = EffectiveLive;
        _liveOverride = effect;
        _liveOverrideBy = ruleName;
        if (EffectiveLive == before) return;
        if (EffectiveLive == "")
        {
            LiveStatus = effect is null ? "" : L("Die Regel „{0}“ zeigt die im Profil gespeicherte Beleuchtung.", ruleName);
            await _live!.StopAsync();
        }
        else await StartLiveAsync();
    }

    // ---------------------------------------------------------------- popup and reconnect

    private void RaiseDpiPopup(int index)
    {
        if (!Settings.ShowDpiPopup || _working is null) return;
        var levels = _working.DpiLevels();
        if (levels.Count == 0) return;
        index = Math.Clamp(index, 0, levels.Count - 1);
        OsdRequested?.Invoke(new OsdInfo($"{levels[index].Dpi} DPI", L("STUFE {0} / {1}", index + 1, levels.Count),
            index, levels.Count, DpiColorSource.Palette[Math.Min(index, DpiColorSource.Palette.Length - 1)]));
    }

    private void RaiseProfilePopup()
    {
        if (!Settings.ShowProfilePopup) return;
        var slot = Slots.FirstOrDefault(s => s.Sector == _currentSector);
        if (slot is null) return;
        var levels = _working?.DpiLevels() ?? [];
        string dpi = levels.Count > 0 ? $"{levels[Math.Clamp(_currentDpiIndex, 0, levels.Count - 1)].Dpi} DPI" : "";
        OsdRequested?.Invoke(new OsdInfo(slot.Name, (L("PROFIL {0} / {1}", slot.Number, Slots.Count) + "  " + dpi).Trim(),
            slot.Number - 1, Slots.Count, new Rgb(0x14, 0xB4, 0xFF)));
    }

    private System.Windows.Threading.DispatcherTimer? _poll;
    private bool _polling;

    /// <summary>Counts changes the app itself makes to DPI level or profile. A poll that started
    /// before such a change reports the old state and must not undo the change.</summary>
    private int _stateVersion;

    /// <summary>
    /// The mouse does not report every change by itself (setting a level from software sends no
    /// event, and G7/G8/G9 may not either), so the active profile and DPI level are polled.
    /// </summary>
    private void StartPolling()
    {
        _poll ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _poll.Tick -= OnPoll;
        _poll.Tick += OnPoll;
        _poll.Start();
    }

    private async void OnPoll(object? sender, EventArgs e)
    {
        if (_polling || _saving || IsBusy || IsDirty || !IsConnected || RomActive) return;
        _polling = true;
        int version = _stateVersion;
        (ushort Profile, int DpiIndex) state;
        try { state = await _session.RunAsync(d => d.PollState()); }
        catch (Exception) { _polling = false; return; } // a missed poll is fine
        try
        {
            var (profile, dpi) = state;
            // the app changed something meanwhile (a click, a save): this answer is out of date
            if (version != _stateVersion || IsDirty || _saving) return;
            bool ownChange = Environment.TickCount64 < _ignoreProfileEventsUntil || Environment.TickCount64 < _ignoreDpiEventsUntil;
            if (profile != _currentSector && !ownChange)
            {
                _profilePopupPending = true;
                RefreshCommand.Execute(null);
            }
            else if (dpi != _currentDpiIndex && profile == _currentSector && !ownChange)
            {
                _currentDpiIndex = dpi;
                UpdateChips();
                RaiseDpiPopup(dpi);
                foreach (var l in DpiLevels) l.IsSelected = l.Index == dpi;
                Raise(nameof(SelectedLevel), nameof(SelectedLevelText));
            }
        }
        catch (Exception ex) { ShowError(ex); }
        finally { _polling = false; }
    }

    private ushort _pressedMask;

    /// <summary>Buttons held on the real mouse (bit = slot), for the drawing.</summary>
    public ushort PressedMask { get => _pressedMask; private set => Set(ref _pressedMask, value); }

    /// <summary>
    /// The button spy makes the mouse report every press and release; the buttons keep working
    /// as usual. Pressed buttons light up on the drawing; on Zuweisungen a press on G4-G9 or a
    /// tilt selects that button (left, right and middle are left out: they click the app itself).
    /// </summary>
    private async Task StartButtonSpyAsync()
    {
        try { await _session.RunAsync(d => { d.SpyStart(); return true; }); }
        catch (Exception) { /* the drawing simply stays still */ }
    }

    private void OnButtons(ushort mask)
    {
        ushort before = PressedMask;
        ushort pressedNow = (ushort)(mask & ~before);
        PressedMask = mask;
        RunAppMacros(before, mask);
        foreach (var h in Hotspots) h.IsPressed = (mask & (1 << h.Slot)) != 0;
        if (Page != "assign" || pressedNow == 0) return;
        for (int slot = 3; slot <= 10; slot++)
            if ((pressedNow & (1 << slot)) != 0) { SelectButton(slot); break; }
    }

    /// <summary>Windows reported a device change: reconnect if the mouse came back.</summary>
    public void OnDevicesChanged()
    {
        if (!IsConnected && !IsBusy) RefreshCommand.Execute(null);
    }
}
