using System.Collections.ObjectModel;
using System.Windows.Input;

namespace G502Hub.App.ViewModels;

public sealed partial class MainViewModel
{
    private int _reportRate = 1000;
    private double _trackValue;
    private bool _loadingSensitivity;

    public ObservableCollection<DpiLevelItem> DpiLevels { get; } = [];
    public ObservableCollection<ChoiceItem> Rates { get; } = [];
    public ICommand AddLevelCommand { get; private set; } = null!;

    public DpiLevelItem? SelectedLevel => DpiLevels.FirstOrDefault(l => l.IsSelected);
    public string SelectedLevelText => SelectedLevel is { } l ? $"{l.Label}: {l.Dpi} DPI" : "";

    /// <summary>Track position 0-100 on a log scale from 100 to 25 600 DPI.</summary>
    public double TrackValue
    {
        get => _trackValue;
        set
        {
            if (!Set(ref _trackValue, value) || _loadingSensitivity || SelectedLevel is not { } level) return;
            level.Dpi = Math.Clamp((int)Math.Round(100 * Math.Pow(256, value / 100) / 50) * 50, 100, 25600);
            Raise(nameof(SelectedLevelText));
            MarkDirty();
            _liveDpiTimer.Stop();
            _liveDpiTimer.Start(); // the sensor follows while dragging (RAM only)
        }
    }

    private static double ToTrack(int dpi) => Math.Log(dpi / 100.0) / Math.Log(256) * 100;

    private void InitSensitivity()
    {
        AddLevelCommand = new RelayCommand(_ =>
        {
            if (DpiLevels.Count >= 5) return;
            var last = DpiLevels.LastOrDefault()?.Dpi ?? 800;
            AddLevel(Math.Min(25600, last * 2), DpiLevels.Count);
            SelectLevel(DpiLevels[^1]);
            MarkDirty();
        }, _ => CanEdit && DpiLevels.Count < 5);
        foreach (var hz in new[] { 125, 250, 500, 1000 })
            Rates.Add(new ChoiceItem($"{hz} Hz", hz, new RelayCommand(() =>
            {
                _reportRate = hz;
                foreach (var r in Rates) r.IsSelected = (int)r.Value == hz;
                MarkDirty();
            })));
    }

    private void AddLevel(int dpi, int index)
    {
        DpiLevelItem item = null!;
        item = new DpiLevelItem
        {
            Index = index,
            Dpi = dpi,
            Select = new RelayCommand(() => SelectLevel(item, apply: true)),
            MakeDefault = new RelayCommand(() => { foreach (var l in DpiLevels) l.IsDefault = l == item; MarkDirty(); }),
            MakeSniper = new RelayCommand(() => { foreach (var l in DpiLevels) l.IsSniper = l == item; MarkDirty(); }),
            Remove = new RelayCommand(_ => RemoveLevel(item), _ => DpiLevels.Count > 1),
        };
        item.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DpiLevelItem.Dpi) && !_loadingSensitivity) { MarkDirty(); Raise(nameof(SelectedLevelText)); }
        };
        DpiLevels.Add(item);
    }

    private void RemoveLevel(DpiLevelItem item)
    {
        if (DpiLevels.Count <= 1) return;
        var rest = DpiLevels.Where(l => l != item).Select(l => (l.Dpi, l.IsDefault, l.IsSniper)).ToList();
        _loadingSensitivity = true;
        DpiLevels.Clear();
        for (int i = 0; i < rest.Count; i++)
        {
            AddLevel(rest[i].Dpi, i);
            DpiLevels[i].IsDefault = rest[i].IsDefault;
            DpiLevels[i].IsSniper = rest[i].IsSniper;
        }
        if (!DpiLevels.Any(l => l.IsDefault)) DpiLevels[0].IsDefault = true;
        if (!DpiLevels.Any(l => l.IsSniper)) DpiLevels[0].IsSniper = true;
        _loadingSensitivity = false;
        SelectLevel(DpiLevels[0]);
        MarkDirty();
    }

    /// <summary>Select a level on the page; with apply the mouse switches to it right away.</summary>
    private async void SelectLevel(DpiLevelItem item, bool apply = false)
    {
        foreach (var l in DpiLevels) l.IsSelected = l == item;
        _loadingSensitivity = true;
        TrackValue = ToTrack(item.Dpi);
        _loadingSensitivity = false;
        Raise(nameof(SelectedLevel), nameof(SelectedLevelText));
        if (!apply || !CanEdit || !IsConnected) return;
        int index = DpiLevels.IndexOf(item);
        _stateVersion++;
        _currentDpiIndex = index; // also what the next save switches to
        UpdateChips();
        _ignoreDpiEventsUntil = Environment.TickCount64 + 1000; // no popup for a click in the app
        // a level that exists only on screen so far is switched to by the pending save
        if (index >= (_working?.DpiLevels().Count ?? 0)) return;
        try
        {
            await _session.RunAsync(d => { d.SetCurrentDpiIndex(index); return true; });
            _stateVersion++;
            UpdateChips();
            SetStatus(L("DPI-Stufe {0} aktiv: {1} DPI", index + 1, item.Dpi), "ok");
        }
        catch (Exception e) { ShowError(e); }
    }

    private void LoadSensitivityFromProfile()
    {
        _loadingSensitivity = true;
        DpiLevels.Clear();
        var p = _working;
        if (p is not null)
        {
            var levels = p.DpiLevels();
            for (int i = 0; i < levels.Count; i++)
            {
                AddLevel(levels[i].Dpi, i);
                DpiLevels[i].IsDefault = levels[i].Slot == p.DefaultDpiIndex;
                DpiLevels[i].IsSniper = levels[i].Slot == p.ShiftDpiIndex;
            }
            _reportRate = p.ReportRateHz;
        }
        foreach (var r in Rates) r.IsSelected = (int)r.Value == _reportRate;
        _loadingSensitivity = false;
        if (DpiLevels.Count > 0) SelectLevel(DpiLevels[Math.Clamp(_currentDpiIndex, 0, DpiLevels.Count - 1)]);
    }

    /// <summary>Put the page's levels into the working profile (compacted into slots 0..n-1).</summary>
    private void WriteSensitivityToProfile()
    {
        if (_working is null || DpiLevels.Count == 0) return;
        for (int i = 0; i < 5; i++) _working.Dpi[i] = i < DpiLevels.Count ? (ushort)DpiLevels[i].Dpi : (ushort)0;
        _working.DefaultDpiIndex = (byte)Math.Max(0, DpiLevels.ToList().FindIndex(l => l.IsDefault));
        _working.ShiftDpiIndex = (byte)Math.Max(0, DpiLevels.ToList().FindIndex(l => l.IsSniper));
        if (_reportRate > 0) _working.ReportIntervalMs = (byte)(1000 / _reportRate);
    }
}
