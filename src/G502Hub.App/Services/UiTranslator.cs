using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace G502Hub.App.Services;

/// <summary>
/// Translates the fixed texts written in the XAML (all German) into the current language.
/// Every element is handled when it loads, and all open windows again when the language
/// changes, so a switch takes effect at once. Only plain texts set in XAML are touched:
/// a bound text comes from the view model, which translates it itself, and text boxes hold
/// what the user typed.
/// </summary>
public static class UiTranslator
{
    private sealed class Slot { public string German = ""; public string Shown = ""; }

    private static readonly ConditionalWeakTable<DependencyObject, Dictionary<DependencyProperty, Slot>> Originals = new();

    private static readonly DependencyProperty[] ElementProperties =
    [
        FrameworkElement.ToolTipProperty,
        AutomationProperties.NameProperty,
        AutomationProperties.HelpTextProperty,
    ];

    public static void Init()
    {
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((s, _) => { if (s is DependencyObject d) TranslateTree(d); }), handledEventsToo: true);
        Loc.Changed += () =>
        {
            foreach (Window w in Application.Current.Windows) TranslateTree(w);
        };
    }

    /// <summary>The element and everything below it, in the visual and the logical tree.</summary>
    public static void TranslateTree(DependencyObject root)
    {
        var seen = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<DependencyObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            if (!seen.Add(d)) continue;
            try { Translate(d); }
            catch (InvalidOperationException ex) { System.Diagnostics.Debug.WriteLine($"UiTranslator: {d.GetType().Name}: {ex.Message}"); } // one element must not stop the rest
            if (d is Visual or System.Windows.Media.Media3D.Visual3D)
                for (int i = 0, n = VisualTreeHelper.GetChildrenCount(d); i < n; i++)
                    stack.Push(VisualTreeHelper.GetChild(d, i));
            foreach (var child in LogicalTreeHelper.GetChildren(d))
                if (child is DependencyObject c) stack.Push(c);
        }
    }

    private static void Translate(DependencyObject d)
    {
        switch (d)
        {
            case TextBox or PasswordBox or RichTextBox:
                break; // user input
            case TextBlock tb:
                if (tb.ReadLocalValue(TextBlock.TextProperty) is string) Apply(tb, TextBlock.TextProperty);
                else foreach (var inline in tb.Inlines.ToList()) TranslateInline(inline); // a new Run text changes the collection
                break;
            case HeaderedContentControl hc:
                Apply(hc, HeaderedContentControl.HeaderProperty);
                Apply(hc, ContentControl.ContentProperty);
                break;
            case HeaderedItemsControl hi:
                Apply(hi, HeaderedItemsControl.HeaderProperty);
                break;
            case Window w:
                Apply(w, Window.TitleProperty);
                break;
            case ContentControl cc:
                Apply(cc, ContentControl.ContentProperty);
                break;
            case Run run:
                Apply(run, Run.TextProperty);
                break;
        }
        foreach (var p in ElementProperties)
            if (d is FrameworkElement) Apply(d, p);
        if (d is FrameworkElement { ToolTip: ToolTip { Content: string } tip }) Apply(tip, ContentControl.ContentProperty);
    }

    private static void TranslateInline(Inline inline)
    {
        switch (inline)
        {
            case Run run: Apply(run, Run.TextProperty); break;
            case Span span: foreach (var child in span.Inlines.ToList()) TranslateInline(child); break;
            case InlineUIContainer { Child: { } child }: TranslateTree(child); break;
        }
    }

    /// <summary>Sets the property to the current language. The German original is kept, so
    /// switching back works; a value the code has set since then becomes the new original.</summary>
    private static void Apply(DependencyObject d, DependencyProperty p)
    {
        var raw = d.ReadLocalValue(p);
        if (raw == DependencyProperty.UnsetValue)
        {
            // texts inside a DataTemplate / ControlTemplate or a style are not local values
            var source = DependencyPropertyHelper.GetValueSource(d, p);
            if (source.IsExpression || source.BaseValueSource is not (BaseValueSource.ParentTemplate or BaseValueSource.Style)) return;
            raw = d.GetValue(p);
        }
        if (raw is not string current || current.Length == 0) return;
        var slots = Originals.GetOrCreateValue(d);
        if (!slots.TryGetValue(p, out var slot) || slot.Shown != current)
        {
            if (!Loc.IsKnown(current)) return; // not a German source text (a name, a number, …)
            slot = new Slot { German = current };
            slots[p] = slot;
        }
        var text = L(slot.German);
        slot.Shown = text;
        if (!ReferenceEquals(text, current) && text != current) d.SetValue(p, text);
    }
}
