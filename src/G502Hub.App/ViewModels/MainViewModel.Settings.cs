using G502Hub.App.Services;

namespace G502Hub.App.ViewModels;

public sealed partial class MainViewModel
{
    public AppSettings Settings { get; } = AppSettings.Load();

    public bool StartWithWindows
    {
        get => AppSettings.StartWithWindows;
        set
        {
            try { AppSettings.StartWithWindows = value; }
            catch (Exception e) { ShowError(e); }
            Raise(nameof(StartWithWindows));
        }
    }

    public bool CloseToTray
    {
        get => Settings.CloseToTray;
        set { Settings.CloseToTray = value; SaveSettings(nameof(CloseToTray)); }
    }

    public bool StartMinimized
    {
        get => Settings.StartMinimized;
        set { Settings.StartMinimized = value; SaveSettings(nameof(StartMinimized)); }
    }

    public bool ShowDpiPopup
    {
        get => Settings.ShowDpiPopup;
        set { Settings.ShowDpiPopup = value; SaveSettings(nameof(ShowDpiPopup)); }
    }

    public bool ShowProfilePopup
    {
        get => Settings.ShowProfilePopup;
        set { Settings.ShowProfilePopup = value; SaveSettings(nameof(ShowProfilePopup)); }
    }

    private void SaveSettings(string property)
    {
        try { Settings.Save(); }
        catch (Exception e) { ShowError(e); }
        Raise(property);
    }
}
