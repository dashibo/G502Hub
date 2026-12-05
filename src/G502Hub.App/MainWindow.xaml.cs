using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using G502Hub.App.Services;
using G502Hub.App.ViewModels;
using G502Hub.App.Views;

namespace G502Hub.App;

public partial class MainWindow : Window
{
    private const int WM_DEVICECHANGE = 0x0219;

    private readonly MainViewModel _vm = new();
    private readonly Dictionary<string, UserControl> _pages = new()
    {
        ["light"] = new LightingView(), ["assign"] = new AssignmentsView(), ["sens"] = new SensitivityView(),
        ["prof"] = new ProfilesView(), ["macro"] = new MacrosView(), ["games"] = new GamesView(),
        ["settings"] = new SettingsView(), ["about"] = new AboutView(),
    };
    private readonly TrayIcon _tray;
    private readonly DispatcherTimer _deviceChange = new() { Interval = TimeSpan.FromMilliseconds(800) };
    private OsdWindow? _osd;
    private bool _exiting, _readyToClose;

    /// <summary>Autostart may begin hidden in the notification area.</summary>
    public bool StartHidden => _vm.Settings.StartMinimized;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        var args = Environment.GetCommandLineArgs();
        int pageArg = Array.IndexOf(args, "--page");
        if (pageArg > 0 && pageArg + 1 < args.Length && _pages.ContainsKey(args[pageArg + 1])) _vm.Page = args[pageArg + 1];
        SidePanel.Content = _pages[_vm.Page];
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Page)) SidePanel.Content = _pages[_vm.Page];
        };
        _vm.OsdRequested += info => (_osd ??= new OsdWindow()).ShowInfo(info);
        _vm.ExitRequested += ExitApp;

        SourceInitialized += (_, _) =>
        {
            DarkTitleBar();
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
        };
        // The window handle must exist even when the app starts hidden: it receives device changes
        new WindowInteropHelper(this).EnsureHandle();
        _deviceChange.Tick += (_, _) => { _deviceChange.Stop(); _vm.OnDevicesChanged(); };

        _tray = new TrayIcon(_vm, ShowFromTray, ExitApp);
        _vm.RefreshCommand.Execute(null);
    }

    /// <summary>Bring the window back from the notification area.</summary>
    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    public void ExitApp()
    {
        _exiting = true;
        Close();
    }

    /// <summary>
    /// The ✕ hides the window when "close to tray" is on. Quitting waits until the last change
    /// is written to the mouse and the live effect has handed the LEDs back.
    /// </summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        if (_readyToClose)
        {
            base.OnClosing(e);
            return;
        }
        e.Cancel = true;
        if (!_exiting && _vm.Settings.CloseToTray)
        {
            Hide();
            _tray.ShowHiddenHint();
            return;
        }
        IsEnabled = false;
        await _vm.ShutdownAsync();
        _tray.Dispose();
        _osd?.Close();
        _readyToClose = true;
        Close();
        Application.Current.Shutdown();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_DEVICECHANGE)
        {
            // several notifications arrive per plug event; act once things are quiet
            _deviceChange.Stop();
            _deviceChange.Start();
        }
        return IntPtr.Zero;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Windows 11: dark caption that matches the app.</summary>
    private void DarkTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        int on = 1;
        DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));          // DWMWA_USE_IMMERSIVE_DARK_MODE
        int caption = 0x0012100E;                                      // COLORREF 0x00BBGGRR = #0E1012
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));     // DWMWA_CAPTION_COLOR
    }
}
