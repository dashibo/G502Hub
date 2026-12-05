using System.Windows;
using System.Windows.Controls;

namespace G502Hub.App.Views;

public partial class SlotsView : UserControl
{
    public SlotsView() => InitializeComponent();

    /// <summary>"Mehr ▾" opens its menu on a normal click.</summary>
    private void More_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.DataContext = button.DataContext;
            menu.IsOpen = true;
        }
    }
}
