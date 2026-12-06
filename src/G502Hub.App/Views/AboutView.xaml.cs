using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace G502Hub.App.Views;

public partial class AboutView : UserControl
{
    public const string KofiUrl = "https://ko-fi.com/devnull53891";

    public AboutView() => InitializeComponent();

    private void Kofi_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(KofiUrl) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "G502 Hub", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
