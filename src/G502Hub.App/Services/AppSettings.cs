using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace G502Hub.App.Services;

/// <summary>The app's own settings (not the mouse's), stored as JSON in %APPDATA%\G502Hub.</summary>
public sealed class AppSettings
{
    public bool CloseToTray { get; set; } = true;
    public bool StartMinimized { get; set; } = true;
    public bool ShowDpiPopup { get; set; } = true;
    public bool ShowProfilePopup { get; set; } = true;

    /// <summary>"de", "en", or "" for the language Windows shows.</summary>
    public string Language { get; set; } = "";

    /// <summary>"" = no live effect, else "screen", "audio", "wave" or "dpi".</summary>
    public string LiveEffect { get; set; } = "";
    public string ScreenAreaDpi { get; set; } = "whole";
    public string ScreenAreaLogo { get; set; } = "center";
    public string AudioMode { get; set; } = "pulse";
    public int LiveBrightness { get; set; } = 100;
    public List<string> SavedColors { get; set; } = [];

    /// <summary>Rules for games and apps, in priority order.</summary>
    public List<G502Hub.Core.Rules.AppRule> Rules { get; set; } = [];
    public bool RulesEnabled { get; set; } = true;

    /// <summary>Profile slot when no rule holds; 0 = the profile that was active before.</summary>
    public int RulesDefaultProfile { get; set; }

    /// <summary>Ask GitHub once a day for a newer version (off until the user turns it on).</summary>
    public bool CheckUpdates { get; set; }
    public DateTime? LastUpdateCheck { get; set; }

    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "G502Hub");
    private static readonly string FilePath = Path.Combine(Dir, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch (Exception)
        {
            // a broken file falls back to the defaults
        }
        return new AppSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }

    // ---------------------------------------------------------------- autostart

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "G502Hub";

    /// <summary>Start with Windows: an entry under HKCU\...\Run, so no admin rights are needed.</summary>
    public static bool StartWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunName) is string;
        }
        set => SetStartWithWindows(value, Environment.ProcessPath!);
    }

    public static void SetStartWithWindows(bool on, string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue(RunName, $"\"{exePath}\" --tray");
        else key.DeleteValue(RunName, throwOnMissingValue: false);
    }
}
