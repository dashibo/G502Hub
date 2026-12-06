using System.Windows.Input;
using G502Hub.Core.Onboard;

namespace G502Hub.App.ViewModels;

/// <summary>A selectable tile (effect, zone, report rate, action...).</summary>
public sealed class ChoiceItem(string label, object value, ICommand pick) : ObservableObject
{
    private readonly string? _tooltip;
    private readonly Func<string>? _tooltipOf;

    /// <summary>Label and Tooltip are German source texts, translated each time they are read,
    /// so items built once follow a language switch.</summary>
    public bool Localized { get; init; }

    /// <summary>What the choice does, shown on hover.</summary>
    public string? Tooltip
    {
        get => _tooltipOf is not null ? _tooltipOf() : Localized && _tooltip is not null ? L(_tooltip) : _tooltip;
        init => _tooltip = value;
    }

    /// <summary>A tooltip with values in it, built in the current language when it is read.</summary>
    public Func<string>? TooltipOf { init => _tooltipOf = value; }

    private bool _isSelected;
    private bool _isEnabled = true;

    public string Label => Localized ? L(label) : label;
    public object Value { get; } = value;
    public ICommand Pick { get; } = pick;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public bool IsEnabled { get => _isEnabled; set => Set(ref _isEnabled, value); }
}

public sealed class ChoiceGroup(string title, IReadOnlyList<ChoiceItem> items) : ObservableObject
{
    /// <summary>The title is a German source text, shown in the current language.</summary>
    public string Title => L(title);
    public IReadOnlyList<ChoiceItem> Items { get; } = items;
}

public sealed class DpiLevelItem : ObservableObject
{
    private int _dpi;
    private bool _isDefault, _isSniper, _isSelected;

    public required int Index { get; init; }
    public string Label => L("Stufe {0}", Index + 1);
    public int Dpi { get => _dpi; set { if (Set(ref _dpi, value)) Raise(nameof(DpiText)); } }
    public string DpiText
    {
        get => Dpi.ToString();
        set { if (int.TryParse(value.Replace("DPI", "").Trim(), out var v)) Dpi = Math.Clamp((v + 25) / 50 * 50, 100, 25600); Raise(nameof(DpiText)); }
    }
    public bool IsDefault { get => _isDefault; set => Set(ref _isDefault, value); }
    public bool IsSniper { get => _isSniper; set => Set(ref _isSniper, value); }
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public required ICommand Select { get; init; }
    public required ICommand MakeDefault { get; init; }
    public required ICommand MakeSniper { get; init; }
    public required ICommand Remove { get; init; }
}

public sealed class SlotItem : ObservableObject
{
    private bool _inCycle, _isActive;
    private string _name = "", _info = "", _ledInfo = "";

    public required int Number { get; init; }
    public required ushort Sector { get; init; }
    public string Title => $"SLOT {Number}";
    public string Name { get => _name; set => Set(ref _name, value); }
    public string Info { get => _info; set => Set(ref _info, value); }
    public string LedInfo { get => _ledInfo; set => Set(ref _ledInfo, value); }
    public required bool IsValid { get; init; }
    public bool InCycle { get => _inCycle; set => Set(ref _inCycle, value); }
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }
    public required ICommand Activate { get; init; }
    public required ICommand ToggleCycle { get; init; }
    public required ICommand Rename { get; init; }
    private IReadOnlyList<SlotAction> _actions = [];
    public IReadOnlyList<SlotAction> Actions { get => _actions; set => Set(ref _actions, value); }
}

/// <summary>A button label on the drawn mouse. Left-side labels are anchored at their right edge.
/// The full name is a German source text, shown in the current language.</summary>
public sealed class ButtonSpot(int slot, string label, string fullName, double x, double y, bool leftSide, ICommand pick) : ObservableObject
{
    private bool _isSelected;
    private string _action = "";
    private string _tooltip = "";

    public bool LeftSide { get; } = leftSide;
    public double Right => 340 - X;
    public string Action { get => _action; set { if (Set(ref _action, value)) Raise(nameof(Text)); } }
    public string Text => string.IsNullOrEmpty(Action) ? Label : $"{Label} · {Action}";
    public string Tooltip { get => _tooltip; set => Set(ref _tooltip, value); }

    public int Slot { get; } = slot;
    public string Label { get; } = label;
    public string FullName => L(fullName);
    public double X { get; } = x;
    public double Y { get; } = y;
    public ICommand Pick { get; } = pick;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    private bool _isPressed;
    /// <summary>The button is held on the real mouse right now (button spy).</summary>
    public bool IsPressed { get => _isPressed; set => Set(ref _isPressed, value); }
}

/// <summary>An assignable action and how to build its binding.</summary>
public sealed record ActionDef(string Group, string Label, Func<Binding?, Binding> Build)
{
    public bool Matches(Binding b)
    {
        var mine = Build(b);
        if (mine is SpecialBinding s1 && b is SpecialBinding s2) return s1.Function == s2.Function;
        if (mine is DisabledBinding && b is DisabledBinding) return true;
        return mine.SameAs(b);
    }
}
