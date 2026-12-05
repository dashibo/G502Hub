using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using G502Hub.App.ViewModels;

namespace G502Hub.App.Views;

/// <summary>
/// The drawn G502 (own vector art). Its DPI LEDs and logo show the working profile's
/// lighting; colour cycle is animated here because WPF has no hue-rotate filter.
/// </summary>
public partial class MouseView : UserControl
{
    public static readonly DependencyProperty DpiLedFillProperty =
        DependencyProperty.Register(nameof(DpiLedFill), typeof(SolidColorBrush), typeof(MouseView));
    public static readonly DependencyProperty LogoFillProperty =
        DependencyProperty.Register(nameof(LogoFill), typeof(SolidColorBrush), typeof(MouseView));

    private readonly SolidColorBrush _cycle = new(Colors.Red);

    public SolidColorBrush? DpiLedFill { get => (SolidColorBrush?)GetValue(DpiLedFillProperty); set => SetValue(DpiLedFillProperty, value); }
    public SolidColorBrush? LogoFill { get => (SolidColorBrush?)GetValue(LogoFillProperty); set => SetValue(LogoFillProperty, value); }

    public MouseView()
    {
        InitializeComponent();
        var anim = new ColorAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromSeconds(6) };
        string[] colors = ["#FF3B5C", "#FFD60A", "#3DDC84", "#14B4FF", "#B06CFF", "#FF3B5C"];
        for (int i = 0; i < colors.Length; i++)
            anim.KeyFrames.Add(new LinearColorKeyFrame((Color)ColorConverter.ConvertFromString(colors[i]), KeyTime.FromPercent(i / 5.0)));
        _cycle.BeginAnimation(SolidColorBrush.ColorProperty, anim);

        // developer aid: G502HUB_SHOW_BUTTONS=1 lights every button shape to check their placement
        if (Environment.GetEnvironmentVariable("G502HUB_SHOW_BUTTONS") == "1") Loaded += (_, _) => ShowPressed(0x7FF);

        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is INotifyPropertyChanged o) o.PropertyChanged -= OnVmChanged;
            if (e.NewValue is INotifyPropertyChanged n) n.PropertyChanged += OnVmChanged;
            Update();
        };
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.DpiLedBrush) or nameof(MainViewModel.LogoBrush)
            or nameof(MainViewModel.DpiLedCycle) or nameof(MainViewModel.LogoCycle))
            Update();
        if (e.PropertyName == nameof(MainViewModel.PressedMask) && DataContext is MainViewModel vm)
            ShowPressed(vm.PressedMask);
    }

    /// <summary>Light the shapes of the buttons that are held; release fades out briefly.</summary>
    private void ShowPressed(ushort mask)
    {
        for (int slot = 0; slot < 11; slot++)
        {
            if (FindName($"Press{slot}") is not UIElement shape) continue;
            bool held = (mask & (1 << slot)) != 0;
            shape.BeginAnimation(OpacityProperty, held
                ? null
                : new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)));
            if (held) shape.Opacity = 1;
        }
    }

    private void Update()
    {
        if (DataContext is not MainViewModel vm) return;
        DpiLedFill = vm.DpiLedCycle ? _cycle : vm.DpiLedBrush as SolidColorBrush;
        LogoFill = vm.LogoCycle ? _cycle : vm.LogoBrush as SolidColorBrush;
    }
}
