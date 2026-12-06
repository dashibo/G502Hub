using System.Collections.ObjectModel;
using System.Windows.Input;
using G502Hub.App.Services;
using G502Hub.Core.Onboard;

namespace G502Hub.App.ViewModels;

/// <summary>Colour picker (hue, saturation, brightness) and the user's saved colours.</summary>
public sealed partial class MainViewModel
{
    private double _hue, _sat = 100, _val = 100;
    private bool _syncingHsv;

    public ObservableCollection<ChoiceItem> SavedColors { get; } = [];
    public ICommand SaveColorCommand { get; private set; } = null!;
    public ICommand RemoveSavedColorCommand { get; private set; } = null!;

    public double Hue { get => _hue; set { if (Set(ref _hue, value)) ApplyHsv(); } }
    public double Saturation { get => _sat; set { if (Set(ref _sat, value)) ApplyHsv(); } }
    public double Value { get => _val; set { if (Set(ref _val, value)) ApplyHsv(); } }
    public bool HasSavedColors => SavedColors.Count > 0;

    private void InitColors()
    {
        SaveColorCommand = new RelayCommand(() =>
        {
            if (Settings.SavedColors.Contains(ColorHex)) return;
            Settings.SavedColors.Add(ColorHex);
            if (Settings.SavedColors.Count > 12) Settings.SavedColors.RemoveAt(0);
            SaveSettings(nameof(HasSavedColors));
            LoadSavedColors();
        });
        RemoveSavedColorCommand = new RelayCommand(p =>
        {
            Settings.SavedColors.Remove((string)p!);
            SaveSettings(nameof(HasSavedColors));
            LoadSavedColors();
        });
        LoadSavedColors();
        SyncHsvFromHex();
    }

    private void LoadSavedColors()
    {
        SavedColors.Clear();
        foreach (var hex in Settings.SavedColors)
            SavedColors.Add(new ChoiceItem(hex, BrushOf(Rgb.Parse(hex)), new RelayCommand(() => ColorHex = hex)) { TooltipOf = () => L("{0} – Rechtsklick entfernt die Farbe", hex) });
        Raise(nameof(HasSavedColors));
    }

    private void ApplyHsv()
    {
        if (_syncingHsv) return;
        var c = ColorMath.FromHsv(_hue / 360, _sat / 100, _val / 100);
        _syncingHsv = true;
        ColorHex = c.ToString();
        _syncingHsv = false;
    }

    /// <summary>Keep the sliders in step when the colour comes from a swatch or the hex field.</summary>
    private void SyncHsvFromHex()
    {
        if (_syncingHsv) return;
        var (h, s, v) = ColorMath.ToHsv(Rgb.Parse(ColorHex));
        _syncingHsv = true;
        if (s > 0 && v > 0) Hue = Math.Round(h * 360);
        Saturation = Math.Round(s * 100);
        Value = Math.Round(v * 100);
        _syncingHsv = false;
    }
}
