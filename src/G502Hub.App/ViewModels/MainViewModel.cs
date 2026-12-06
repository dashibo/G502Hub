using System.Collections.ObjectModel;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using G502Hub.Core.Device;
using G502Hub.Core.Keys;
using G502Hub.Core.Onboard;
using G502Hub.Core.Services;

namespace G502Hub.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    /// <summary>German source names of the buttons by slot; <see cref="ButtonNames"/> gives them translated.</summary>
    private static readonly string[] ButtonKeys =
        ["Linke Taste", "Rechte Taste", "Mittlere Taste", "G4 · Zurück", "G5 · Vor", "G6 · Sniper", "G7", "G8", "G9", "Tilt rechts", "Tilt links"];

    /// <summary>The button names by slot in the current language.</summary>
    public static string[] ButtonNames => Array.ConvertAll(ButtonKeys, k => L(k));

    private readonly DeviceSession _session = new();
    private readonly Dispatcher _ui = Application.Current.Dispatcher;
    private readonly DispatcherTimer _liveDpiTimer;
    private readonly DispatcherTimer _autoSaveTimer;
    private int _editGeneration;
    private bool _saving;
    private int _saveFailures;
    private long _ignoreDpiEventsUntil;
    private bool _profilePopupPending;
    private long _ignoreProfileEventsUntil;

    // ---- connection / device state
    private bool _isConnected, _isBusy, _romActive, _canEdit;
    private string _status = L("Suche G502 HERO …"), _statusKind = "info";
    private string _deviceName = "G502 HERO", _firmware = "", _profileChip = "—", _dpiChip = "—";
    private string _conflictWarning = "";
    private string _page = "light";
    private OnboardInfo? _info;
    private ProfileDirectory? _directory;
    private ushort _currentSector;
    private int _currentDpiIndex;
    private Profile? _working;
    private bool _dirty;

    public MainViewModel()
    {
        _session.ProfileChanged += sector => _ui.BeginInvoke(() =>
        {
            // Saving hops to another profile and back; those events are our own
            if (_saving || Environment.TickCount64 < _ignoreProfileEventsUntil || sector == _currentSector) return;
            _profilePopupPending = true; // shown once the new profile is loaded
            RefreshCommand!.Execute(null);
        });
        _session.DpiIndexChanged += i => _ui.BeginInvoke(() =>
        {
            _currentDpiIndex = i;
            UpdateChips();
            // G7/G8 on the mouse; changes made by the app itself (saving, a click on a level) stay quiet
            if (!_saving && Environment.TickCount64 >= _ignoreDpiEventsUntil && Environment.TickCount64 >= _ignoreProfileEventsUntil)
                RaiseDpiPopup(i);
        });
        _session.ButtonsChanged += mask => _ui.BeginInvoke(() => OnButtons(mask));
        _session.Disconnected += _ => _ui.BeginInvoke(() =>
        {
            IsConnected = false;
            _runner.StopAll(); // lets go of anything an app macro holds down
            SetStatus(L("Maus getrennt. Sobald sie wieder steckt, verbindet sich G502 Hub von selbst."), "error");
        });
        // the app lives as long as this view model, so the static event holds nothing too long
        Loc.Changed += () => _ui.BeginInvoke(OnLanguageChanged);

        _liveDpiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        _liveDpiTimer.Tick += async (_, _) =>
        {
            _liveDpiTimer.Stop();
            var level = SelectedLevel;
            if (level is null || !IsConnected) return;
            try { await _session.RunAsync(d => { d.SetDpi(level.Dpi); return true; }); } catch { /* preview only */ }
        };

        // Every change is written to the mouse once the user pauses for a moment
        _autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _autoSaveTimer.Tick += async (_, _) =>
        {
            _autoSaveTimer.Stop();
            try
            {
                await SaveAsync();
                _saveFailures = 0;
                _autoSaveTimer.Interval = TimeSpan.FromMilliseconds(400);
            }
            catch (Exception e) when (e is TimeoutException or IOException && ++_saveFailures <= 5)
            {
                // The mouse sometimes stops answering for a second or two. Nothing was committed
                // (a write is only committed when complete), so simply try again a little later.
                SetStatus(L("Die Maus antwortet gerade nicht – neuer Versuch ({0}/5) …", _saveFailures), "warn");
                _autoSaveTimer.Interval = TimeSpan.FromSeconds(2);
                _autoSaveTimer.Start();
            }
            catch (Exception e)
            {
                _saveFailures = 0;
                _autoSaveTimer.Interval = TimeSpan.FromMilliseconds(400);
                ShowError(e);
            }
        };

        RefreshCommand = new AsyncCommand(_ => RefreshAsync(), ShowError);
        NavigateCommand = new RelayCommand(p => Page = (string)p!);
        InitLighting();
        InitLive();
        InitColors();
        InitMacros();
        InitSensitivity();
        InitAssignments();
        InitProfiles();
        InitGames();
        InitUpdates();
        DetectConflicts();
    }

    // =================================================================== shell

    public ICommand RefreshCommand { get; }
    public ICommand NavigateCommand { get; }

    public string Page
    {
        get => _page;
        set
        {
            if (!Set(ref _page, value)) return;
            Raise(nameof(PageTitle), nameof(ShowMouse), nameof(ShowSlots), nameof(ShowHotspots), nameof(ShowMacroEditor), nameof(ShowMacroGuide), nameof(ShowRules));
            if (value != "macro") IsRecording = false;
        }
    }

    public string PageTitle => Page switch
    {
        "light" => "LIGHTSYNC", "assign" => L("ZUWEISUNGEN"), "sens" => L("EMPFINDLICHKEIT"), "prof" => L("PROFILE"),
        "macro" => L("MAKROS"), "games" => L("SPIELE & APPS"), "settings" => L("EINSTELLUNGEN"), _ => "INFO",
    };

    public bool ShowMouse => Page is not ("prof" or "macro" or "games");
    public bool ShowSlots => Page == "prof";
    public bool ShowHotspots => Page is "assign" or "sens";

    public bool IsConnected { get => _isConnected; private set { if (Set(ref _isConnected, value)) Raise(nameof(ConnectionText)); } }
    public string ConnectionText => IsConnected ? L("Verbunden") : L("Nicht verbunden");
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public string StatusKind { get => _statusKind; private set => Set(ref _statusKind, value); }
    public string DeviceName { get => _deviceName; private set => Set(ref _deviceName, value); }
    public string Firmware { get => _firmware; private set => Set(ref _firmware, value); }
    public string ProfileChip { get => _profileChip; private set => Set(ref _profileChip, value); }
    public string DpiChip { get => _dpiChip; private set => Set(ref _dpiChip, value); }
    public string ConflictWarning { get => _conflictWarning; private set => Set(ref _conflictWarning, value); }

    /// <summary>The mouse runs its factory profiles; user settings need the user area set up first.</summary>
    public bool RomActive { get => _romActive; private set => Set(ref _romActive, value); }

    /// <summary>The active profile is a valid user profile that can be edited.</summary>
    public bool CanEdit { get => _canEdit; private set => Set(ref _canEdit, value); }

    public bool IsDirty { get => _dirty; private set { if (Set(ref _dirty, value)) Raise(nameof(DirtyText)); } }
    public string DirtyText => IsDirty ? L("Ungespeicherte Änderungen") : "";

    public string AboutText { get; private set; } = "";

    private void SetStatus(string text, string kind = "info")
    {
        Status = text;
        StatusKind = kind;
    }

    private void ShowError(Exception e)
    {
        IsBusy = false;
        SetStatus(e is AggregateException a ? a.InnerException!.Message : e.Message, "error");
    }

    private void DetectConflicts()
    {
        var names = Process.GetProcesses().Select(p => p.ProcessName.ToLowerInvariant()).ToHashSet();
        var found = new List<string>();
        if (names.Any(n => n.StartsWith("lghub"))) found.Add("Logitech G HUB");
        if (names.Any(n => n.StartsWith("logi_lamparray"))) found.Add(L("Logitech LampArray-Dienst (Rest von G HUB)"));
        if (names.Contains("openrgb")) found.Add("OpenRGB");
        ConflictWarning = found.Count == 0 ? ""
            : L("Läuft gerade: {0}. Diese Programme können Beleuchtung und Profile überschreiben.", string.Join(", ", found));
    }

    /// <summary>
    /// After a language switch: every view model raises PropertyChanged for all properties, so
    /// computed texts follow by themselves. Texts stored in properties or built into items are
    /// made again here in the new language.
    /// </summary>
    private void OnLanguageChanged()
    {
        DetectConflicts();
        UpdateAboutText();
        UpdateChips();
        foreach (var slot in Slots)
        {
            // a slot without a name of its own shows the default name in the current language
            slot.Name = SlotDisplayName(slot.Name, slot.Number);
            if (_slotProfiles.TryGetValue(slot.Sector, out var p))
            {
                slot.Info = SlotInfo(p);
                slot.LedInfo = SlotLedInfo(p);
            }
            slot.Actions = BuildSlotActions(slot, _slotEntries);
        }
        RebuildProfileChoices();
        RefreshHotspotLabels();
        LoadMacroList();
        ShowMacro();
        if (!Settings.RulesEnabled) ActiveRuleText = L("Automatik aus");
        _coverKey = null; // the cover text is written again on the next tick
    }

    // =================================================================== loading

    private sealed record Snapshot(
        string Name, string Firmware, OnboardInfo Info, ushort Current, int DpiIndex, int Dpi,
        ProfileDirectory? UserDir, ProfileDirectory Dir, Dictionary<ushort, Profile> Profiles, Profile? Active, string Features);

    public async Task RefreshAsync()
    {
        IsBusy = true;
        try
        {
            if (!_session.IsConnected) await _session.ConnectAsync();
            int generation = _editGeneration;
            var snap = await _session.RunAsync(d =>
            {
                var info = d.GetOnboardInfo();
                var current = d.GetCurrentProfile();
                var userDir = d.UserDirectory();
                var dir = userDir ?? d.ReadDirectory();
                var profiles = dir.Entries.ToDictionary(e => e.Sector, e => d.ReadProfile(e.Sector));
                var active = profiles.GetValueOrDefault(current) ?? d.ReadProfile(current);
                var features = string.Join("\n", d.Features().Select(f => $"{f.Index,2}  0x{f.Id:X4}  v{f.Version}"));
                return new Snapshot(d.Name(), string.Join(" · ", d.Firmware().Select(f => f.Version)), info, current,
                    d.GetCurrentDpiIndex(), d.GetDpi(), userDir, dir, profiles, active, features);
            });
            Apply(snap, keepWorking: generation != _editGeneration);
            bool firstConnect = !IsConnected;
            IsConnected = true;
            if (firstConnect)
            {
                _ = BackupInBackgroundAsync();
                _ = StartLiveAsync(); // the live effect chosen last time
                StartPolling();
                _ = StartButtonSpyAsync();
            }
            await RepairLeftButtonsAsync(snap);
            if (_profilePopupPending)
            {
                _profilePopupPending = false;
                RaiseProfilePopup();
            }
            SetStatus(RomActive
                ? L("Die Maus nutzt ihre Werksprofile. Unter „Profile“ die Nutzerprofile einrichten, um Einstellungen zu speichern.")
                : L("Bereit."), RomActive ? "warn" : "ok");
        }
        catch (G502Hub.Core.Hidpp.DeviceNotFoundException e)
        {
            IsConnected = false;
            SetStatus(L("G502 HERO nicht gefunden. Ist sie eingesteckt? {0}", e.Message), "error");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Apply(Snapshot s, bool keepWorking = false)
    {
        _info = s.Info;
        _directory = s.UserDir ?? s.Dir;
        _currentSector = s.Current;
        _currentDpiIndex = s.DpiIndex;
        DeviceName = s.Name;
        Firmware = s.Firmware;
        RomActive = s.Current >= G502.Rom;
        var active = s.Active;
        CanEdit = !RomActive && active is { LooksValid: true };
        if (!keepWorking)
        {
            _working = active?.Clone();
            IsDirty = false;
        }

        _snapshot = s;
        UpdateAboutText();

        LoadSlots(s);
        RebuildProfileChoices();
        if (!keepWorking) LoadWorkingIntoPages();
        UpdateChips(s.Dpi);
    }

    private Snapshot? _snapshot;

    private void UpdateAboutText()
    {
        if (_snapshot is not { } s) return;
        AboutText = $"{s.Name}\nUSB 046D:C08B · HID++ 4.2\nFirmware: {s.Firmware}\n" +
                    L("Onboard: Format {0}, {1} Profile, {2} × {3} B", s.Info.ProfileFormat, s.Info.ProfileCount, s.Info.SectorCount, s.Info.SectorSize) + "\n" +
                    (RomActive ? L("Aktiv: Werksprofil {0}", s.Current - G502.Rom) : L("Aktiv: Sektor 0x{0:X4}", s.Current)) +
                    $"\n\nFeatures:\n{s.Features}";
        Raise(nameof(AboutText));
    }

    /// <summary>
    /// Safety net: a profile whose left button does not click left (an old assignment, an import,
    /// another program) makes the mouse unusable, so it is repaired right away and the user told.
    /// </summary>
    private async Task RepairLeftButtonsAsync(Snapshot s)
    {
        if (s.UserDir is null || s.Current >= G502.Rom) return;
        var broken = s.Profiles.Where(kv => kv.Value.LooksValid && !IsLeftClick(kv.Value.Buttons[0])).Select(kv => kv.Key).ToList();
        if (broken.Count == 0) return;
        try
        {
            await _session.WriteAsync(d =>
            {
                foreach (var sector in broken)
                {
                    var p = d.ReadProfile(sector);
                    p.Buttons[0] = MouseButtonBinding.Button(0);
                    d.WriteProfile(sector, p);
                }
                if (broken.Contains(d.GetCurrentProfile())) d.ReloadCurrentProfile();
            });
            foreach (var sector in broken)
                Library.AppButtons.Remove(G502Hub.App.Services.MacroLibrary.ButtonKey(sector, false, 0));
            if (_working is not null && broken.Contains(_currentSector)) _working.Buttons[0] = MouseButtonBinding.Button(0);
            RefreshAssignmentSelection();
            SetStatus(L("Sicherheit: Die linke Taste war in Profil {0} nicht Linksklick und wurde zurückgesetzt.", string.Join(", ", broken)), "warn");
        }
        catch (Exception e) { ShowError(e); }
    }

    private void UpdateChips(int? liveDpi = null)
    {
        ProfileChip = RomActive ? L("WERKSPROFIL {0}", _currentSector - G502.Rom)
            : Slots.FirstOrDefault(x => x.Sector == _currentSector) is { } slot && slot.Name != DefaultSlotName(slot.Number)
                ? L("PROFIL {0} · {1}", _currentSector, slot.Name.ToUpperInvariant()) : L("PROFIL {0}", _currentSector);
        var levels = _working?.DpiLevels() ?? [];
        if (levels.Count == 0) { DpiChip = liveDpi is int d ? $"{d} DPI" : "—"; return; }
        int idx = Math.Clamp(_currentDpiIndex, 0, levels.Count - 1);
        DpiChip = L("{0} DPI · STUFE {1}/{2}", levels[idx].Dpi, idx + 1, levels.Count);
    }

    private void LoadWorkingIntoPages()
    {
        LoadLightingFromProfile();
        LoadSensitivityFromProfile();
        LoadAssignmentsFromProfile();
    }

    private void MarkDirty()
    {
        IsDirty = true;
        _editGeneration++;
        if (!CanEdit) return;
        _autoSaveTimer.Stop();
        _autoSaveTimer.Start();
    }

    // =================================================================== saving

    public ICommand SaveCommand => _saveCommand ??= new AsyncCommand(_ => SaveAsync(), ShowError, () => CanEdit && IsDirty && !IsBusy);
    private ICommand? _saveCommand;

    public ICommand DiscardCommand => _discardCommand ??= new AsyncCommand(async _ =>
    {
        await ReleaseLedPreviewAsync();
        await RefreshAsync();
    }, ShowError, () => IsDirty);
    private ICommand? _discardCommand;

    private async Task SaveAsync()
    {
        if (_working is null || !CanEdit || !IsDirty) return;
        if (_saving) { _autoSaveTimer.Start(); return; }
        _saving = true;
        _stateVersion++;
        int generation = _editGeneration;
        WriteSensitivityToProfile();
        SetStatus(L("Speichere auf der Maus …"));
        var sector = _currentSector;
        var profile = _working.Clone();
        int dpiIndex = Math.Clamp(_currentDpiIndex, 0, Math.Max(0, profile.DpiLevels().Count - 1));
        int levelCount = profile.DpiLevels().Count;
        ushort? other = _directory?.Entries.Where(e => e.Sector != sector && e.Enabled).Select(e => (ushort?)e.Sector).FirstOrDefault();
        bool releaseLeds = _ledPreview;
        try
        {
            await _session.WriteAsync(d =>
            {
                if (releaseLeds) d.SetLedSoftwareControl(false);
                d.WriteProfile(sector, profile);
                d.ReloadCurrentProfile(dpiIndex, other, levelCount);
            });
            if (releaseLeds) _ledPreview = false;
        }
        finally
        {
            _saving = false;
            _ignoreProfileEventsUntil = Environment.TickCount64 + 1500;
        }
        UpdateSlot(sector, profile);
        UpdateChips();
        if (generation == _editGeneration)
        {
            IsDirty = false;
            SetStatus(_session.LastBackupPath is string b
                ? L("Gespeichert. Backup dieser Sitzung: {0}", System.IO.Path.GetFileName(b)) : L("Gespeichert."), "ok");
        }
        else
        {
            _autoSaveTimer.Start(); // changed again while saving
        }
    }

    /// <summary>The session backup runs right after connecting, so saving later is quick.</summary>
    private async Task BackupInBackgroundAsync()
    {
        try
        {
            var path = await _session.EnsureBackupAsync();
            if (StatusKind != "error" && !_saving) SetStatus(L("Bereit. Backup des Mausspeichers: {0}", System.IO.Path.GetFileName(path)), RomActive ? "warn" : "ok");
        }
        catch (Exception e)
        {
            SetStatus(L("Backup fehlgeschlagen – Schreiben ist trotzdem geschützt, es wird beim Speichern erneut versucht: {0}", e.Message), "warn");
        }
    }

    /// <summary>Finish a pending or running save before the app closes: cutting a write off
    /// half-way would leave the sector as it was, but the user's last change would be lost.</summary>
    public async Task ShutdownAsync()
    {
        _autoSaveTimer.Stop();
        try
        {
            _runner.StopAll(); // lets go of anything an app macro holds down
            if (_live is not null) await _live.StopAsync(); // hands the LEDs back to the profile
            if (IsConnected) await _session.RunAsync(d => { d.SpyStop(); return true; });
            if (IsDirty && CanEdit) await SaveAsync();
            for (int i = 0; _saving && i < 200; i++) await Task.Delay(50);
            if (_ledPreview) await ReleaseLedPreviewAsync();
        }
        catch (Exception e)
        {
            ShowError(e);
        }
        _session.Dispose();
    }

    internal static Brush BrushOf(Rgb c) => new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
}

