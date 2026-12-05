using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using G502Hub.App.ViewModels;

namespace G502Hub.App.Views;

public partial class SensitivityView : UserControl
{
    public SensitivityView() => InitializeComponent();

    private static void SelectLevelOf(object sender)
    {
        if ((sender as FrameworkElement)?.DataContext is DpiLevelItem { IsSelected: false } level)
            level.Select.Execute(null);
    }

    /// <summary>A click anywhere in a row selects that level (and switches the mouse to it).</summary>
    private void Row_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => SelectLevelOf(sender);

    private void Value_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => SelectLevelOf(sender);

    /// <summary>Enter applies the typed DPI value right away.</summary>
    private void Value_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox box) return;
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        box.SelectAll();
        e.Handled = true;
    }
}
