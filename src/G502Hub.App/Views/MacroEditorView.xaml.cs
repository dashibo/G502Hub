using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using G502Hub.App.ViewModels;

namespace G502Hub.App.Views;

public partial class MacroEditorView : UserControl
{
    public MacroEditorView() => InitializeComponent();

    private MainViewModel? Vm => DataContext as MainViewModel;

    /// <summary>Start recording with the focus in the recorder box.</summary>
    private void Record_Click(object sender, RoutedEventArgs e) =>
        Dispatcher.BeginInvoke(() => { if (Vm?.IsRecording == true) Recorder.Focus(); }, System.Windows.Threading.DispatcherPriority.Input);

    private void Recorder_PreviewKeyDown(object sender, KeyEventArgs e) => Forward(e, down: true);
    private void Recorder_PreviewKeyUp(object sender, KeyEventArgs e) => Forward(e, down: false);

    private void Forward(KeyEventArgs e, bool down)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        Vm?.RecordMacroKey(KeyInterop.VirtualKeyFromKey(key), down, Environment.TickCount64);
    }

    private void Name_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox box) box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }
}
