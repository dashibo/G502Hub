using System.Collections.ObjectModel;
using System.Windows.Input;
using G502Hub.App.Services;
using G502Hub.Core.Keys;
using G502Hub.Core.Onboard;

namespace G502Hub.App.ViewModels;

/// <summary>One row of the step list in the macro editor.</summary>
public sealed record MacroStepRow(int Index, string Text, ICommand Up, ICommand Down, ICommand Remove);

/// <summary>Macro library, editor, recorder and running app macros from button presses.</summary>
public sealed partial class MainViewModel
{
    public MacroLibrary Library { get; } = MacroLibrary.Load();
    private readonly MacroRunner _runner = new();
    private MacroDef? _macro;
    private bool _recording;
    private string _newText = "", _newDelay = "100";
    private long _recLastUp, _recDown;
    private int _recVk;
    private byte _recMods;

    public ObservableCollection<ChoiceItem> MacroList { get; } = [];
    public ObservableCollection<MacroStepRow> MacroSteps { get; } = [];
    public ObservableCollection<ChoiceItem> MacroRepeats { get; } = [];
    public ICommand NewMacroCommand { get; private set; } = null!;
    public ICommand DeleteMacroCommand { get; private set; } = null!;
    public ICommand AddDelayCommand { get; private set; } = null!;
    public ICommand AddTextCommand { get; private set; } = null!;
    public ICommand AddClickCommand { get; private set; } = null!;
    public ICommand AddWheelCommand { get; private set; } = null!;
    public ICommand AddMediaCommand { get; private set; } = null!;
    public ICommand ToggleRecordCommand { get; private set; } = null!;
    public ICommand RunOnboardCommand { get; private set; } = null!;
    public ICommand RunAppCommand { get; private set; } = null!;

    public bool HasMacro => _macro is not null;
    public bool NoMacro => _macro is null;
    private bool _guideOpen;
    public ICommand ToggleGuideCommand { get; private set; } = null!;

    /// <summary>The guide shows while no macro is selected, or when opened with „? Anleitung“.</summary>
    public bool ShowMacroGuide => Page == "macro" && (_macro is null || _guideOpen);
    public bool ShowMacroEditor => Page == "macro" && _macro is not null && !_guideOpen;
    public string GuideButtonText => _guideOpen && _macro is not null ? L("Zurück zum Editor") : L("? Anleitung");
    public bool IsRecording { get => _recording; private set { if (Set(ref _recording, value)) Raise(nameof(RecordLabel)); } }
    public string RecordLabel => IsRecording ? L("■ Aufnahme beenden") : L("● Aufnehmen");
    public string NewText { get => _newText; set => Set(ref _newText, value); }
    public string NewDelay { get => _newDelay; set => Set(ref _newDelay, value); }

    public string MacroName
    {
        get => _macro?.Name ?? "";
        set
        {
            if (_macro is null || string.IsNullOrWhiteSpace(value)) return;
            _macro.Name = value.Trim();
            SaveLibrary();
            foreach (var m in MacroList) if (m.Value == _macro) { var i = MacroList.IndexOf(m); MacroList[i] = MacroChoice(_macro); }
            RefreshAssignmentSelection();
        }
    }

    public bool IsOnboardMacro => _macro?.Run == MacroRun.Onboard;
    public bool IsAppMacro => _macro?.Run == MacroRun.App;
    public string MacroRunHint => _macro?.Run == MacroRun.App
        ? L("Die App führt das Makro aus: sie kann Text in jedem Layout tippen und wiederholen. Dafür muss G502 Hub laufen (auch im Infobereich).")
        : L("Das Makro wird in die Maus geschrieben und läuft ohne App, an jedem PC. Text wird mit den Tasten deines aktuellen Tastaturlayouts getippt.");

    private void InitMacros()
    {
        NewMacroCommand = new RelayCommand(() =>
        {
            var m = new MacroDef { Name = L("Makro {0}", Library.Macros.Count + 1) };
            Library.Macros.Add(m);
            SaveLibrary();
            LoadMacroList();
            SelectMacro(m);
        });
        DeleteMacroCommand = new RelayCommand(_ =>
        {
            if (_macro is null) return;
            if (System.Windows.MessageBox.Show(L("Makro „{0}“ löschen? Tasten, die es auf der Maus ausführen, behalten ihre Kopie.", _macro.Name),
                    L("Makro löschen"), System.Windows.MessageBoxButton.OKCancel) != System.Windows.MessageBoxResult.OK) return;
            Library.Macros.Remove(_macro);
            foreach (var k in Library.AppButtons.Where(kv => kv.Value == _macro.Id).Select(kv => kv.Key).ToList()) Library.AppButtons.Remove(k);
            SaveLibrary();
            SelectMacro(null);
            LoadMacroList();
        }, _ => HasMacro);
        AddDelayCommand = new RelayCommand(() => { if (int.TryParse(NewDelay, out var ms) && ms > 0) AddItem(MacroItem.Delay(Math.Min(ms, 600_000))); });
        AddTextCommand = new RelayCommand(() =>
        {
            if (string.IsNullOrEmpty(NewText)) return;
            AddItem(new MacroItem { Kind = "text", Text = NewText });
            NewText = "";
        });
        AddClickCommand = new RelayCommand(p => AddItem(new MacroItem { Kind = "click", Value = int.Parse((string)p!), Ms = 40 }));
        AddWheelCommand = new RelayCommand(p => AddItem(new MacroItem { Kind = "wheel", Value = int.Parse((string)p!) }));
        AddMediaCommand = new RelayCommand(p => AddItem(new MacroItem { Kind = "media", Consumer = (ushort)p!, Ms = 30 }));
        ToggleRecordCommand = new RelayCommand(_ => { IsRecording = !IsRecording; _recLastUp = 0; _recMods = 0; _recVk = 0; }, _ => HasMacro);
        ToggleGuideCommand = new RelayCommand(() => { _guideOpen = !_guideOpen; RaiseMacroPanes(); });
        RunOnboardCommand = new RelayCommand(() => SetRun(MacroRun.Onboard));
        RunAppCommand = new RelayCommand(() => SetRun(MacroRun.App));
        // built once: labels and tooltips are German source texts, translated when shown (Localized)
        foreach (var (rep, label, tip) in new[]
                 {
                     (MacroRepeat.Once, "Einmal", "Jeder Druck spielt das Makro einmal ab"),
                     (MacroRepeat.WhileHeld, "Solange gehalten", "Wiederholt das Makro, solange die Taste gedrückt ist"),
                     (MacroRepeat.Toggle, "Ein/Aus", "Erster Druck startet die Wiederholung, der nächste stoppt sie"),
                     (MacroRepeat.Hold, "Halten umschalten", "Erster Druck hält die Tasten/Klicks des Makros gedrückt, der nächste lässt los"),
                 })
            MacroRepeats.Add(new ChoiceItem(label, rep, new RelayCommand(() => { if (_macro is null) return; _macro.Repeat = rep; SaveLibrary(); ShowMacro(); })) { Tooltip = tip, Localized = true });
        LoadMacroList();
        _runnerHooked = true;
    }

    private bool _runnerHooked;

    private ChoiceItem MacroChoice(MacroDef m) => new($"{m.Name}{(m.Run == MacroRun.App ? "  · App" : "")}", m, new RelayCommand(() => SelectMacro(m)))
    {
        IsSelected = m == _macro,
        TooltipOf = () => m.Run == MacroRun.App ? L("Läuft über die App") : L("Wird in die Maus geschrieben"),
    };

    private void LoadMacroList()
    {
        MacroList.Clear();
        foreach (var m in Library.Macros) MacroList.Add(MacroChoice(m));
        RebuildMacroAssignChoices();
    }

    private void SelectMacro(MacroDef? m)
    {
        _macro = m;
        _guideOpen = false;
        IsRecording = false;
        foreach (var c in MacroList) c.IsSelected = c.Value == m;
        ShowMacro();
    }

    private void SetRun(MacroRun run)
    {
        if (_macro is null) return;
        _macro.Run = run;
        if (run == MacroRun.Onboard) _macro.Repeat = MacroRepeat.Once;
        SaveLibrary();
        LoadMacroList();
        ShowMacro();
    }

    private void ShowMacro()
    {
        MacroSteps.Clear();
        if (_macro is not null)
        {
            for (int i = 0; i < _macro.Items.Count; i++)
            {
                int idx = i;
                MacroSteps.Add(new MacroStepRow(i + 1, _macro.Items[i].Describe,
                    new RelayCommand(() => MoveItem(idx, -1)), new RelayCommand(() => MoveItem(idx, +1)),
                    new RelayCommand(() => { _macro.Items.RemoveAt(idx); SaveLibrary(); ShowMacro(); })));
            }
            foreach (var r in MacroRepeats) r.IsSelected = (MacroRepeat)r.Value == _macro.Repeat;
        }
        Raise(nameof(HasMacro), nameof(NoMacro), nameof(MacroName), nameof(IsOnboardMacro), nameof(IsAppMacro), nameof(MacroRunHint));
        RaiseMacroPanes();
    }

    private void RaiseMacroPanes() => Raise(nameof(ShowMacroGuide), nameof(ShowMacroEditor), nameof(GuideButtonText));

    private void MoveItem(int index, int by)
    {
        if (_macro is null) return;
        int to = index + by;
        if (to < 0 || to >= _macro.Items.Count) return;
        (_macro.Items[index], _macro.Items[to]) = (_macro.Items[to], _macro.Items[index]);
        SaveLibrary();
        ShowMacro();
    }

    private void AddItem(MacroItem item)
    {
        if (_macro is null) return;
        _macro.Items.Add(item);
        SaveLibrary();
        ShowMacro();
    }

    private void SaveLibrary()
    {
        try { Library.Save(); }
        catch (Exception e) { ShowError(e); }
    }

    /// <summary>Recorder: keys pressed in the editor while recording, with their timing.</summary>
    public void RecordMacroKey(int vk, bool down, long timeMs)
    {
        if (!IsRecording || _macro is null) return;
        byte mod = HidKeys.ModifierFromVirtualKey(vk);
        if (mod != 0)
        {
            if (down) _recMods |= mod; else _recMods &= (byte)~mod;
            return;
        }
        if (down)
        {
            if (_recVk == vk) return; // key repeat
            if (_recLastUp > 0 && timeMs - _recLastUp > 15) _macro.Items.Add(MacroItem.Delay((int)(timeMs - _recLastUp)));
            _recVk = vk;
            _recDown = timeMs;
            return;
        }
        if (vk != _recVk) return;
        byte usage = HidKeys.UsageFromVirtualKey(vk);
        if (usage != 0) _macro.Items.Add(MacroItem.Key(_recMods, usage, (int)Math.Clamp(timeMs - _recDown, 10, 5000)));
        _recVk = 0;
        _recLastUp = timeMs;
        SaveLibrary();
        ShowMacro();
    }

    // ---------------------------------------------------------------- running app macros

    /// <summary>The G-Shift layer is active while its button is held.</summary>
    private bool GShiftHeld(ushort mask)
    {
        if (_working is null) return false;
        int slot = Array.FindIndex(_working.Buttons, b => b is SpecialBinding { Function: SpecialFunction.GShift });
        return slot >= 0 && (mask & (1 << slot)) != 0;
    }

    private void RunAppMacros(ushort before, ushort now)
    {
        if (!_runnerHooked || RomActive) return;
        bool gshift = GShiftHeld(now) || GShiftHeld(before);
        for (int slot = 0; slot < 11; slot++)
        {
            bool was = (before & (1 << slot)) != 0, isNow = (now & (1 << slot)) != 0;
            if (was == isNow) continue;
            var id = Library.AppButtons.GetValueOrDefault(MacroLibrary.ButtonKey(_currentSector, gshift, slot))
                     ?? Library.AppButtons.GetValueOrDefault(MacroLibrary.ButtonKey(_currentSector, false, slot));
            if (Library.Find(id) is not { } macro) continue;
            if (isNow) _runner.Press(slot, macro); else _runner.Release(slot, macro);
        }
    }

    // ---------------------------------------------------------------- assigning to buttons

    public ObservableCollection<ChoiceItem> MacroAssignChoices { get; } = [];
    public bool HasMacros => Library.Macros.Count > 0;

    private void RebuildMacroAssignChoices()
    {
        MacroAssignChoices.Clear();
        foreach (var m in Library.Macros)
        {
            var macro = m;
            MacroAssignChoices.Add(new ChoiceItem($"{m.Name}{(m.Run == MacroRun.App ? "  · App" : "")}", m,
                new AsyncCommand(_ => AssignMacroAsync(macro), ShowError))
            {
                TooltipOf = () => macro.Run == MacroRun.App
                    ? L("Die Taste wird in der Maus stummgeschaltet, die App führt das Makro aus (App muss laufen)")
                    : L("Das Makro wird in die Maus geschrieben und läuft ohne App"),
            });
        }
        Raise(nameof(HasMacros));
        RefreshAssignmentSelection();
    }

    private async Task AssignMacroAsync(MacroDef macro)
    {
        if (Layer is not { } layer || !CanEdit) return;
        if (macro.Items.Count == 0) throw new InvalidOperationException(L("Das Makro hat noch keine Schritte."));
        int slot = _selectedButton;
        if (!AllowAssign(macro.Run == MacroRun.App ? new DisabledBinding() : new MacroBinding(0, 0), L("Makro „{0}“", macro.Name))) return;
        string key = MacroLibrary.ButtonKey(_currentSector, _gshiftLayer, slot);
        if (macro.Run == MacroRun.App)
        {
            layer[slot] = new DisabledBinding();
            Library.AppButtons[key] = macro.Id;
            SaveLibrary();
            MarkDirty();
            RefreshAssignmentSelection();
            SetStatus(L("{0} führt jetzt „{1}“ über die App aus.", ButtonNames[slot], macro.Name), "ok");
            return;
        }
        var steps = macro.ToOnboardSteps();
        SetStatus(L("Schreibe „{0}“ in die Maus …", macro.Name));
        var noFreeSpace = L("Kein freier Makrospeicher mehr in der Maus.");
        var working = _working!;
        var binding = await _session.WriteAsync(d =>
        {
            // every profile's macros stay; the edited profile counts as it is now
            var profiles = d.ReadDirectory().Entries.Where(e => e.Sector != _currentSector).Select(e => d.ReadProfile(e.Sector)).Append(working);
            var free = d.FreeMacroSectors(profiles);
            if (free.Count == 0) throw new InvalidOperationException(noFreeSpace);
            return d.WriteMacro(steps, free);
        });
        layer[slot] = binding;
        Library.AppButtons.Remove(key);
        Library.OnboardPages[binding.Page.ToString()] = macro.Id;
        SaveLibrary();
        MarkDirty();
        RefreshAssignmentSelection();
        SetStatus(L("„{0}“ liegt jetzt in der Maus (Sektor {1}) und läuft auf {2}.", macro.Name, binding.Page, ButtonNames[slot]), "ok");
    }

    /// <summary>A readable name for what a button does, macros by their name.</summary>
    private string? MacroNameFor(int slot, Binding? b)
    {
        if (b is MacroBinding mb && Library.Find(Library.OnboardPages.GetValueOrDefault(mb.Page.ToString())) is { } om) return om.Name;
        if (b is DisabledBinding && Library.Find(Library.AppButtons.GetValueOrDefault(MacroLibrary.ButtonKey(_currentSector, _gshiftLayer, slot))) is { } am)
            return am.Name + " (App)";
        return null;
    }
}
