using System.Windows.Controls;
using System.Windows.Input;
using G502Hub.App.ViewModels;
using G502Hub.Core.Keys;

namespace G502Hub.App.Views;

public partial class AssignmentsView : UserControl
{
    public AssignmentsView() => InitializeComponent();

    /// <summary>Capture a key combination instead of typing into the box.</summary>
    private void Recorder_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not MainViewModel vm) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        int vk = KeyInterop.VirtualKeyFromKey(key);
        byte mods = 0;
        if (Keyboard.IsKeyDown(Key.LeftCtrl)) mods |= HidKeys.LCtrl;
        if (Keyboard.IsKeyDown(Key.RightCtrl)) mods |= HidKeys.RCtrl;
        if (Keyboard.IsKeyDown(Key.LeftShift)) mods |= HidKeys.LShift;
        if (Keyboard.IsKeyDown(Key.RightShift)) mods |= HidKeys.RShift;
        if (Keyboard.IsKeyDown(Key.LeftAlt)) mods |= HidKeys.LAlt;
        if (Keyboard.IsKeyDown(Key.RightAlt)) mods |= HidKeys.RAlt;
        if (Keyboard.IsKeyDown(Key.LWin)) mods |= HidKeys.LWin;
        if (Keyboard.IsKeyDown(Key.RWin)) mods |= HidKeys.RWin;
        // AltGr arrives as Ctrl+RightAlt on German layouts; keep only AltGr
        if ((mods & HidKeys.RAlt) != 0) mods &= unchecked((byte)~HidKeys.LCtrl);
        vm.RecordKey(vk, mods);
    }
}
