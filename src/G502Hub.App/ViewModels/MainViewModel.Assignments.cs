using System.Collections.ObjectModel;
using System.Windows.Input;
using G502Hub.App.Services;
using G502Hub.Core.Keys;
using G502Hub.Core.Onboard;
using KeyBinding = G502Hub.Core.Onboard.KeyBinding;

namespace G502Hub.App.ViewModels;

public sealed partial class MainViewModel
{
    private int _selectedButton = 5;
    private bool _gshiftLayer;
    private string _assignTab = "commands";
    private KeyBinding? _recorded;

    public ObservableCollection<ButtonSpot> Hotspots { get; } = [];
    public ObservableCollection<ChoiceGroup> CommandGroups { get; } = [];
    public ObservableCollection<ChoiceItem> MediaKeys { get; } = [];
    public ICommand LayerCommand { get; private set; } = null!;
    public ICommand AssignTabCommand { get; private set; } = null!;
    public ICommand RestoreButtonCommand { get; private set; } = null!;
    public ICommand DisableButtonCommand { get; private set; } = null!;
    public ICommand AssignRecordedCommand { get; private set; } = null!;

    public bool IsPrimaryLayer => !_gshiftLayer;
    public bool IsGShiftLayer => _gshiftLayer;
    public string AssignTab { get => _assignTab; set { if (Set(ref _assignTab, value)) Raise(nameof(IsCommandsTab), nameof(IsKeysTab), nameof(IsMediaTab), nameof(IsMacrosTab)); } }
    public bool IsCommandsTab => AssignTab == "commands";
    public bool IsKeysTab => AssignTab == "keys";
    public bool IsMediaTab => AssignTab == "media";
    public bool IsMacrosTab => AssignTab == "macros";
    public string SelectedButtonTitle => _gshiftLayer
        ? L("{0} · G-Shift-Ebene", ButtonNames[_selectedButton]) : L("{0} · Primär", ButtonNames[_selectedButton]);
    public string SelectedButtonAction => MacroNameFor(_selectedButton, CurrentBinding) is string m ? L("Makro „{0}“", m) : CurrentBinding?.Describe() ?? "—";
    public string RecordedKeyText => _recorded?.Describe() ?? L("Klicken und Tastenkombination drücken");

    /// <summary>False for the locked left button: the key recorder is greyed out then.</summary>
    public bool CanChangeSelected => CanEdit && !LeftButtonLocked;

    public string GShiftHint => ButtonWith(SpecialFunction.GShift) is string g
        ? L("Diese Ebene gilt, solange {0} gehalten wird. So bekommt jede Taste eine zweite Funktion.", g)
        : L("Diese Ebene gilt, solange eine G-Shift-Taste gehalten wird. Noch ist keine belegt: unter PRIMÄR einer Taste „G-Shift“ zuweisen.");

    public string SniperHint => ButtonWith(SpecialFunction.DpiShift) is string s
        ? s.StartsWith("G6")
            ? L("Sniper-Taste: {0} (die rote Taste vorne an der Daumenablage). Solange du sie hältst, gilt die Sniper-Stufe.", s)
            : L("Sniper-Taste: {0}. Solange du sie hältst, gilt die Sniper-Stufe.", s)
        : L("Keine Taste ist als Sniper belegt. Unter Zuweisungen einer Taste „DPI-Shift (Sniper)“ geben.");

    public string DpiButtonsHint => (ButtonWith(SpecialFunction.DpiDown), ButtonWith(SpecialFunction.DpiUp)) is (string down, string up)
        ? L("{0} schaltet eine Stufe runter, {1} eine hoch (die zwei Tasten links neben der linken Maustaste).", down, up)
        : L("Mit den Tasten „DPI hoch/runter“ (unter Zuweisungen) schaltest du durch die Stufen.");

    private Binding[]? Layer => _gshiftLayer ? _working?.GShift : _working?.Buttons;
    private Binding? CurrentBinding => Layer?[_selectedButton];

    private void InitAssignments()
    {
        LayerCommand = new RelayCommand(p => { _gshiftLayer = (string)p! == "g"; Raise(nameof(IsPrimaryLayer), nameof(IsGShiftLayer)); RefreshAssignmentSelection(); });
        AssignTabCommand = new RelayCommand(p => AssignTab = (string)p!);
        RestoreButtonCommand = new RelayCommand(_ => Assign(DefaultFor(_selectedButton, _gshiftLayer)), _ => CanEdit);
        DisableButtonCommand = new RelayCommand(_ => Assign(new DisabledBinding()), _ => CanEdit && !LeftButtonLocked);
        AssignRecordedCommand = new RelayCommand(_ => { if (_recorded is not null) Assign(_recorded); }, _ => CanEdit && _recorded is not null && !LeftButtonLocked);

        // Physical slots and where their labels sit on the drawn mouse (canvas 340 × 520).
        // Left-side labels end at X (they grow to the left), right-side ones start at X.
        (int Slot, string Label, double X, double Y, bool Left)[] spots =
        [
            (0, "L", 116, 2, true), (10, "Tilt L", 150, 32, true), (7, "G8", 84, 76, true), (6, "G7", 84, 120, true),
            (5, "G6", 34, 244, true), (4, "G5", 30, 294, true), (3, "G4", 34, 340, true),
            (1, "R", 232, 20, false), (9, "Tilt R", 192, 58, false), (2, "M", 192, 98, false), (8, "G9", 186, 162, false),
        ];
        foreach (var s in spots)
            Hotspots.Add(new ButtonSpot(s.Slot, s.Label, ButtonKeys[s.Slot], s.X, s.Y, s.Left, new RelayCommand(() => SelectButton(s.Slot))));

        var catalog = new List<ActionDef>();
        for (int i = 0; i < MouseButtonBinding.Names.Length; i++)
        {
            int b = i;
            catalog.Add(new("MAUS", MouseButtonBinding.Names[i], _ => MouseButtonBinding.Button(b)));
        }
        void Special(string group, string label, SpecialFunction f) => catalog.Add(new(group, label, old => MakeSpecial(f, old)));
        Special("SCROLLEN", "Scrollen links", SpecialFunction.TiltLeft);
        Special("SCROLLEN", "Scrollen rechts", SpecialFunction.TiltRight);
        Special("SCROLLEN", "Scrollen hoch", SpecialFunction.ScrollUp);
        Special("SCROLLEN", "Scrollen runter", SpecialFunction.ScrollDown);
        Special("EMPFINDLICHKEIT", "DPI hoch", SpecialFunction.DpiUp);
        Special("EMPFINDLICHKEIT", "DPI runter", SpecialFunction.DpiDown);
        Special("EMPFINDLICHKEIT", "DPI-Zyklus", SpecialFunction.DpiCycle);
        Special("EMPFINDLICHKEIT", "DPI Standard", SpecialFunction.DpiDefault);
        Special("EMPFINDLICHKEIT", "DPI-Shift (Sniper)", SpecialFunction.DpiShift);
        Special("PROFILE", "Nächstes Profil", SpecialFunction.ProfileNext);
        Special("PROFILE", "Vorheriges Profil", SpecialFunction.ProfilePrev);
        Special("PROFILE", "Profil-Zyklus", SpecialFunction.ProfileCycle);
        Special("PROFILE", "G-Shift", SpecialFunction.GShift);
        catalog.Add(new("SONSTIGES", "Deaktiviert", _ => new DisabledBinding()));
        catalog.Add(new("SONSTIGES", "Keine Aktion", old => MakeSpecial(SpecialFunction.Noop, old)));

        var tips = new Dictionary<string, string>
        {
            ["Linksklick"] = "Wie die linke Maustaste", ["Rechtsklick"] = "Wie die rechte Maustaste",
            ["Mittelklick"] = "Wie ein Klick aufs Mausrad", ["Zurück"] = "Eine Seite zurück (Browser, Explorer)",
            ["Vor"] = "Eine Seite vor (Browser, Explorer)",
            ["Scrollen links"] = "Seitlich nach links scrollen", ["Scrollen rechts"] = "Seitlich nach rechts scrollen",
            ["Scrollen hoch"] = "Eine Raste nach oben scrollen", ["Scrollen runter"] = "Eine Raste nach unten scrollen",
            ["DPI hoch"] = "Eine DPI-Stufe höher (schneller)", ["DPI runter"] = "Eine DPI-Stufe tiefer (langsamer)",
            ["DPI-Zyklus"] = "Durch alle DPI-Stufen schalten, nach der letzten wieder die erste",
            ["DPI Standard"] = "Zurück zur Standard-DPI-Stufe",
            ["DPI-Shift (Sniper)"] = "Solange gehalten: Sniper-Stufe (langsam, zum präzisen Zielen)",
            ["Nächstes Profil"] = "Zum nächsten Onboard-Profil", ["Vorheriges Profil"] = "Zum vorherigen Onboard-Profil",
            ["Profil-Zyklus"] = "Durch die Profile schalten, die im G9-Zyklus angehakt sind",
            ["G-Shift"] = "Solange gehalten: alle Tasten nutzen ihre zweite Belegung (Reiter G-SHIFT)",
            ["Deaktiviert"] = "Die Taste tut nichts", ["Keine Aktion"] = "Die Taste tut nichts (Firmware-Variante)",
        };
        // built once: groups, labels and tooltips are German source texts, translated when shown
        foreach (var g in catalog.GroupBy(a => a.Group))
            CommandGroups.Add(new ChoiceGroup(g.Key, g.Select(a => new ChoiceItem(a.Label, a,
                new RelayCommand(() => Assign(a.Build(CurrentBinding)))) { Localized = true, Tooltip = tips.GetValueOrDefault(a.Label) }).ToList()));
        foreach (var (usage, name) in HidKeys.Consumer)
            MediaKeys.Add(new ChoiceItem(name, usage, new RelayCommand(() => Assign(new ConsumerBinding(usage)))) { Localized = true });
        Hotspots.First(h => h.Slot == _selectedButton).IsSelected = true;
    }

    /// <summary>Special functions reuse the tail bytes this profile already uses (FF FF from the
    /// factory, 00 00 from G HUB), so a rewrite looks like the rest of the sector.</summary>
    private SpecialBinding MakeSpecial(SpecialFunction f, Binding? old)
    {
        var sample = old as SpecialBinding ?? _working?.Buttons.OfType<SpecialBinding>().FirstOrDefault();
        return sample is null ? new SpecialBinding(f) : new SpecialBinding(f, sample.Arg, sample.Reserved);
    }

    private static Binding DefaultFor(int slot, bool gshift)
    {
        if (gshift) return new UnassignedBinding();
        return slot switch
        {
            <= 4 => MouseButtonBinding.Button(slot),
            5 => new SpecialBinding(SpecialFunction.DpiShift),
            6 => new SpecialBinding(SpecialFunction.DpiDown),
            7 => new SpecialBinding(SpecialFunction.DpiUp),
            8 => new SpecialBinding(SpecialFunction.ProfileCycle),
            9 => new SpecialBinding(SpecialFunction.TiltRight),
            _ => new SpecialBinding(SpecialFunction.TiltLeft),
        };
    }

    private void SelectButton(int slot)
    {
        _selectedButton = slot;
        foreach (var h in Hotspots) h.IsSelected = h.Slot == slot;
        if (Page != "assign") Page = "assign";
        RefreshAssignmentSelection();
    }

    /// <summary>True for a binding that still clicks left.</summary>
    public static bool IsLeftClick(Binding? b) => b is MouseButtonBinding m && (m.Mask & 1) != 0;

    /// <summary>The left button on the normal layer is locked: without it the mouse cannot be used.</summary>
    private bool LeftButtonLocked => !_gshiftLayer && _selectedButton == 0;

    public bool ShowLeftLockHint => LeftButtonLocked;

    /// <summary>
    /// May the selected button get this binding? The left button keeps left click; replacing
    /// right or middle click asks first, since the mouse then loses that click.
    /// </summary>
    private bool AllowAssign(Binding binding, string what)
    {
        if (LeftButtonLocked && !IsLeftClick(binding))
        {
            SetStatus(L("Die linke Taste bleibt immer Linksklick, damit die Maus bedienbar bleibt. Für Makros G4–G9 oder die G-Shift-Ebene nutzen."), "warn");
            return false;
        }
        if (!_gshiftLayer && _selectedButton is 1 or 2 && Layer?[_selectedButton] is MouseButtonBinding old && !(binding is MouseButtonBinding nb && nb.Mask == old.Mask))
        {
            var text = _selectedButton == 1
                ? L("Die rechte Taste bekommt „{0}“ und klickt danach nicht mehr (Rechtsklick).\n\nTipp: Die G-Shift-Ebene oder G4–G9 lassen die normalen Klicks unberührt.\n\nTrotzdem zuweisen?", what)
                : L("Die mittlere Taste bekommt „{0}“ und klickt danach nicht mehr (Mittelklick).\n\nTipp: Die G-Shift-Ebene oder G4–G9 lassen die normalen Klicks unberührt.\n\nTrotzdem zuweisen?", what);
            if (System.Windows.MessageBox.Show(text, L("Klick ersetzen?"),
                    System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes)
                return false;
        }
        return true;
    }

    private void Assign(Binding binding)
    {
        if (Layer is not { } layer || !CanEdit) return;
        if (!AllowAssign(binding, MacroNameFor(_selectedButton, binding) ?? binding.Describe())) return;
        layer[_selectedButton] = binding;
        // an ordinary action replaces an app macro on this button
        if (Library.AppButtons.Remove(MacroLibrary.ButtonKey(_currentSector, _gshiftLayer, _selectedButton))) SaveLibrary();
        MarkDirty();
        RefreshAssignmentSelection();
    }

    private void LoadAssignmentsFromProfile() => RefreshAssignmentSelection();

    /// <summary>A short name for the drawn mouse, e.g. "Sniper" for DPI shift.</summary>
    private static string ShortName(Binding? b) => b switch
    {
        null => "",
        SpecialBinding { Function: SpecialFunction.DpiShift } => "Sniper",
        SpecialBinding { Function: SpecialFunction.DpiUp } => "DPI +",
        SpecialBinding { Function: SpecialFunction.DpiDown } => "DPI −",
        SpecialBinding { Function: SpecialFunction.DpiCycle } => L("DPI-Zyklus"),
        SpecialBinding { Function: SpecialFunction.ProfileCycle } => L("Profil wechseln"),
        SpecialBinding { Function: SpecialFunction.TiltLeft } => "Scroll ←",
        SpecialBinding { Function: SpecialFunction.TiltRight } => "Scroll →",
        SpecialBinding { Function: SpecialFunction.GShift } => "G-Shift",
        MouseButtonBinding m when m.Mask == 1 => L("Klick"),
        MouseButtonBinding m when m.Mask == 2 => L("Rechtsklick"),
        UnassignedBinding => "–",
        DisabledBinding => L("aus"),
        _ => b.Describe(),
    };

    /// <summary>The physical button that currently has a function, e.g. "G6" for DPI shift.</summary>
    private string? ButtonWith(SpecialFunction f)
    {
        if (_working is null) return null;
        int slot = Array.FindIndex(_working.Buttons, b => b is SpecialBinding s && s.Function == f);
        return slot < 0 ? null : ButtonNames[slot].Split(" · ")[0]; // "G6", not "G6 · Sniper"
    }

    private void RefreshHotspotLabels()
    {
        foreach (var h in Hotspots)
        {
            var b = Layer?[h.Slot];
            h.Action = MacroNameFor(h.Slot, b) ?? ShortName(b);
            h.Tooltip = _gshiftLayer
                ? L("{0} (G-Shift-Ebene): {1}\nKlicken, um die Belegung zu ändern.", h.FullName, b?.Describe() ?? "–")
                : L("{0}: {1}\nKlicken, um die Belegung zu ändern.", h.FullName, b?.Describe() ?? "–");
        }
        Raise(nameof(SniperHint), nameof(GShiftHint), nameof(DpiButtonsHint));
    }

    private void RefreshAssignmentSelection()
    {
        var current = CurrentBinding;
        foreach (var g in CommandGroups)
            foreach (var item in g.Items)
            {
                item.IsSelected = current is not null && ((ActionDef)item.Value).Matches(current);
                item.IsEnabled = CanEdit && (!LeftButtonLocked || ((ActionDef)item.Value).Label == "Linksklick");
            }
        foreach (var m in MacroAssignChoices)
        {
            m.IsSelected = MacroNameFor(_selectedButton, current) is not null &&
                           (current is MacroBinding mb && Library.OnboardPages.GetValueOrDefault(mb.Page.ToString()) == ((MacroDef)m.Value).Id
                            || current is DisabledBinding && Library.AppButtons.GetValueOrDefault(MacroLibrary.ButtonKey(_currentSector, _gshiftLayer, _selectedButton)) == ((MacroDef)m.Value).Id);
            m.IsEnabled = CanEdit && !LeftButtonLocked;
        }
        foreach (var m in MediaKeys)
        {
            m.IsSelected = current is ConsumerBinding c && c.Usage == (ushort)m.Value;
            m.IsEnabled = CanEdit && !LeftButtonLocked;
        }
        Raise(nameof(SelectedButtonTitle), nameof(SelectedButtonAction), nameof(ShowLeftLockHint), nameof(CanChangeSelected));
        RefreshHotspotLabels();
    }

    /// <summary>Called by the key recorder box with a Windows virtual key and the held modifiers.</summary>
    public void RecordKey(int virtualKey, byte heldModifiers)
    {
        byte mod = HidKeys.ModifierFromVirtualKey(virtualKey);
        byte usage = mod == 0 ? HidKeys.UsageFromVirtualKey(virtualKey) : (byte)0;
        if (mod == 0 && usage == 0) return;
        _recorded = new KeyBinding((byte)(heldModifiers | mod), usage);
        Raise(nameof(RecordedKeyText));
    }
}
