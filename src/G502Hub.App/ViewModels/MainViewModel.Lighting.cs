using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using G502Hub.Core.Onboard;

namespace G502Hub.App.ViewModels;

public sealed partial class MainViewModel
{
    public static readonly string[] SwatchColors =
        ["#14B4FF", "#3DDC84", "#FF3B5C", "#FF8A1F", "#FFD60A", "#B06CFF", "#FF4FD8", "#FFFFFF"];

    private string _zone = "both";
    private LedEffectType _effect = LedEffectType.Fixed;
    private string _colorHex = "#14B4FF";
    private int _brightness = 100;
    private double _periodSeconds = 8;
    private bool _ledPreview;
    private string _lightTab = "onboard";
    private bool _loadingLighting;

    public ObservableCollection<ChoiceItem> Zones { get; } = [];
    public ObservableCollection<ChoiceItem> Effects { get; } = [];
    public ObservableCollection<ChoiceItem> Swatches { get; } = [];
    public ObservableCollection<ChoiceItem> LiveEffects { get; } = [];
    public ICommand LightTabCommand { get; private set; } = null!;

    public string LightTab
    {
        get => _lightTab;
        set { if (Set(ref _lightTab, value)) Raise(nameof(IsOnboardTab), nameof(IsLiveTab)); }
    }

    public bool IsOnboardTab { get => LightTab == "onboard"; set { if (value) LightTab = "onboard"; } }
    public bool IsLiveTab { get => LightTab == "live"; set { if (value) LightTab = "live"; } }

    public string ColorHex
    {
        get => _colorHex;
        set
        {
            try { Rgb.Parse(value); } catch { Raise(nameof(ColorHex)); return; }
            if (Set(ref _colorHex, value.ToUpperInvariant())) { Raise(nameof(ColorBrush)); SyncHsvFromHex(); LightingChanged(); }
        }
    }

    public Brush ColorBrush => BrushOf(Rgb.Parse(ColorHex));

    public int Brightness { get => _brightness; set { if (Set(ref _brightness, Math.Clamp(value, 1, 100))) LightingChanged(); } }
    public double PeriodSeconds { get => _periodSeconds; set { if (Set(ref _periodSeconds, Math.Round(Math.Clamp(value, 1, 20), 1))) LightingChanged(); } }
    public bool ShowColor => _effect is LedEffectType.Fixed or LedEffectType.Breathing;
    public bool ShowSpeed => _effect is LedEffectType.Breathing or LedEffectType.Cycle;
    public bool ShowBrightness => _effect is LedEffectType.Breathing or LedEffectType.Cycle;

    // ---- what the drawn mouse shows
    public Brush DpiLedBrush => LedBrush(0);
    public Brush LogoBrush => LedBrush(1);
    public bool DpiLedCycle => _working?.Leds[0].Effect == LedEffectType.Cycle;
    public bool LogoCycle => _working?.Leds[1].Effect == LedEffectType.Cycle;
    public bool DpiLedBreathing => _working?.Leds[0].Effect == LedEffectType.Breathing;
    public bool LogoBreathing => _working?.Leds[1].Effect == LedEffectType.Breathing;

    private Brush LedBrush(int zone)
    {
        var led = _working?.Leds[zone];
        return led?.Effect switch
        {
            LedEffectType.Fixed or LedEffectType.Breathing => BrushOf(led.Color),
            LedEffectType.Cycle => new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x5C)),
            null => new SolidColorBrush(Color.FromRgb(0x14, 0xB4, 0xFF)),
            _ => new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x35)),
        };
    }

    private void InitLighting()
    {
        LightTabCommand = new RelayCommand(p => LightTab = (string)p!);
        // built once: labels and tooltips are German source texts, translated when shown (Localized)
        foreach (var (id, label, tip) in new[]
                 {
                     ("both", "Beide", "DPI-Leiste und Logo gemeinsam einstellen"),
                     ("dpi", "DPI-Leiste", "Die drei kleinen LEDs links an der Maus"),
                     ("logo", "Logo", "Das beleuchtete Zeichen auf dem Handrücken"),
                 })
            Zones.Add(new ChoiceItem(label, id, new RelayCommand(() => SelectZone(id))) { IsSelected = id == _zone, Tooltip = tip, Localized = true });
        foreach (var (id, label, tip) in new[]
                 {
                     (LedEffectType.Fixed, "Fest", "Eine Farbe, dauerhaft"),
                     (LedEffectType.Breathing, "Atmen", "Die Farbe wird langsam heller und dunkler"),
                     (LedEffectType.Cycle, "Farbzyklus", "Läuft durch alle Farben des Regenbogens"),
                     (LedEffectType.Off, "Aus", "Beleuchtung ausschalten"),
                 })
            Effects.Add(new ChoiceItem(label, id, new RelayCommand(() => SelectEffect(id))) { IsSelected = id == _effect, Tooltip = tip, Localized = true });
        foreach (var hex in SwatchColors)
            Swatches.Add(new ChoiceItem(hex, BrushOf(Rgb.Parse(hex)), new RelayCommand(() => ColorHex = hex)));
    }

    private void SelectZone(string id)
    {
        _zone = id;
        foreach (var z in Zones) z.IsSelected = (string)z.Value == id;
        LoadLightingFromProfile(); // show the settings of the zone just picked
    }

    private void SelectEffect(LedEffectType id)
    {
        _effect = id;
        foreach (var e in Effects) e.IsSelected = (LedEffectType)e.Value == id;
        Raise(nameof(ShowColor), nameof(ShowSpeed), nameof(ShowBrightness));
        LightingChanged();
    }

    private IEnumerable<int> SelectedZoneIndexes => _zone switch { "dpi" => [0], "logo" => [1], _ => [0, 1] };

    private void LoadLightingFromProfile()
    {
        if (_working is null) return;
        _loadingLighting = true;
        var led = _working.Leds[_zone == "logo" ? 1 : 0];
        _effect = Enum.IsDefined(led.Effect) ? led.Effect : LedEffectType.Fixed;
        foreach (var e in Effects) e.IsSelected = (LedEffectType)e.Value == _effect;
        if (led.Effect is LedEffectType.Fixed or LedEffectType.Breathing) _colorHex = led.Color.ToString();
        if (led.Effect is LedEffectType.Breathing or LedEffectType.Cycle)
        {
            _brightness = led.Brightness;
            _periodSeconds = Math.Clamp(led.PeriodMs / 1000.0, 1, 20);
        }
        SyncHsvFromHex();
        Raise(nameof(ColorHex), nameof(ColorBrush), nameof(Brightness), nameof(PeriodSeconds),
              nameof(ShowColor), nameof(ShowSpeed), nameof(ShowBrightness));
        RaiseMouse();
        _loadingLighting = false;
    }

    private void RaiseMouse() => Raise(nameof(DpiLedBrush), nameof(LogoBrush), nameof(DpiLedCycle), nameof(LogoCycle),
        nameof(DpiLedBreathing), nameof(LogoBreathing));

    private LedEffect BuildEffect(LedEffect old)
    {
        var color = Rgb.Parse(ColorHex);
        var period = (ushort)(PeriodSeconds * 1000);
        LedEffect fresh = _effect switch
        {
            LedEffectType.Fixed => LedEffect.Fixed(color),
            LedEffectType.Breathing => LedEffect.Breathing(color, period, Brightness),
            LedEffectType.Cycle => LedEffect.Cycle(period, Brightness),
            _ => LedEffect.Off(),
        };
        return fresh with { Raw = old.Raw }; // keeps unknown bytes while the effect type stays
    }

    private async void LightingChanged()
    {
        if (_loadingLighting || _working is null || !CanEdit) return;
        foreach (var z in SelectedZoneIndexes) _working.Leds[z] = BuildEffect(_working.Leds[z]);
        RaiseMouse();
        MarkDirty();
        if (!IsConnected) return;
        // Live preview in the mouse's RAM; nothing is written until "Speichern"
        var leds = SelectedZoneIndexes.Select(z => (z, _working.Leds[z])).ToList();
        try
        {
            await _session.RunAsync(d =>
            {
                if (!_ledPreview) d.SetLedSoftwareControl(true);
                foreach (var (z, led) in leds) d.SetLed(z, led);
                return true;
            });
            _ledPreview = true;
        }
        catch (Exception e)
        {
            SetStatus(L("Vorschau nicht möglich: {0}", e.Message), "warn");
        }
    }

    private async Task ReleaseLedPreviewAsync()
    {
        if (!_ledPreview) return;
        _ledPreview = false;
        await _session.RunAsync(d => { d.SetLedSoftwareControl(false); d.ReloadCurrentProfile(); return true; });
    }
}
