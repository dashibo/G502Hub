using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32;

namespace G502Hub.App.Services;

/// <summary>
/// Installs the portable EXE for the current user only (no admin rights): a copy in
/// %LOCALAPPDATA%\Programs\G502Hub, a Start-menu entry and an entry under Windows
/// Settings › Apps for uninstalling. Settings, macros and backups stay in %APPDATA%\G502Hub.
/// </summary>
public static class Installer
{
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\G502Hub";

    public static string InstallDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "G502Hub");
    public static string InstalledExe => Path.Combine(InstallDir, "G502Hub.exe");
    public static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "G502 Hub.lnk");
    public static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "G502 Hub.lnk");
    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "G502Hub");

    /// <summary>The app is the one-file EXE (dist). A debug build is a folder of files and cannot install itself.</summary>
    public static bool IsSingleFile => string.IsNullOrEmpty(typeof(Installer).Assembly.Location);

    public static bool IsInstalled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
            return key is not null && File.Exists(InstalledExe);
        }
    }

    public static bool RunningInstalled =>
        string.Equals(Path.GetFullPath(Environment.ProcessPath ?? ""), InstalledExe, StringComparison.OrdinalIgnoreCase);

    public static string VersionText
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
            return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
    }

    /// <summary>Copy this EXE into the install folder, add shortcuts and the uninstall entry.</summary>
    public static void Install(bool desktopShortcut)
    {
        if (!IsSingleFile) throw new InvalidOperationException(L("Installieren geht nur mit der fertigen EXE (dist\\G502Hub.exe)."));
        var source = Environment.ProcessPath!;
        Directory.CreateDirectory(InstallDir);
        if (!RunningInstalled) File.Copy(source, InstalledExe, overwrite: true);

        var description = L("Maus-Software für die Logitech G502 HERO");
        CreateShortcut(StartMenuLink, InstalledExe, description);
        if (desktopShortcut) CreateShortcut(DesktopLink, InstalledExe, description);
        Register();
        if (AppSettings.StartWithWindows) AppSettings.SetStartWithWindows(true, InstalledExe); // autostart follows the copy
    }

    /// <summary>The entry under Settings › Apps; written again after an update for the new version.</summary>
    public static void Register()
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", "G502 Hub");
        key.SetValue("DisplayVersion", VersionText);
        key.SetValue("Publisher", "G502 Hub (Open Source)");
        key.SetValue("DisplayIcon", InstalledExe);
        key.SetValue("InstallLocation", InstallDir);
        key.SetValue("UninstallString", $"\"{InstalledExe}\" --uninstall");
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        if (File.Exists(InstalledExe))
            key.SetValue("EstimatedSize", (int)(new FileInfo(InstalledExe).Length / 1024), RegistryValueKind.DWord);
        if (Updater.Repo is { } repo) key.SetValue("URLInfoAbout", $"https://github.com/{repo}");
    }

    /// <summary>Remove shortcuts, autostart and the uninstall entry; the folder is deleted right
    /// after this process has ended (a running EXE cannot delete itself).</summary>
    public static void Uninstall(bool removeData)
    {
        foreach (var link in new[] { StartMenuLink, DesktopLink })
            try { if (File.Exists(link)) File.Delete(link); } catch (IOException) { }
        try { AppSettings.StartWithWindows = false; } catch (Exception) { }
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);

        // waits until this process has ended (it may still show a message), then deletes
        var targets = new List<string> { InstallDir };
        if (removeData) targets.Add(DataDir);
        static string Quote(string s) => "'" + s.Replace("'", "''") + "'";
        var script = $"Wait-Process -Id {Environment.ProcessId} -Timeout 600 -ErrorAction SilentlyContinue; Start-Sleep -Seconds 1; " +
                     string.Join("; ", targets.Select(t => $"Remove-Item -LiteralPath {Quote(t)} -Recurse -Force -ErrorAction SilentlyContinue"));
        Process.Start(new ProcessStartInfo("powershell.exe")
        {
            ArgumentList = { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-Command", script },
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetTempPath(), // not inside the folder that is to go
        });
    }

    // ---------------------------------------------------------------- shortcuts

    private static void CreateShortcut(string path, string target, string description)
    {
        var link = (IShellLinkW)new ShellLink();
        link.SetPath(target);
        link.SetWorkingDirectory(Path.GetDirectoryName(target)!);
        link.SetDescription(description);
        link.SetIconLocation(target, 0);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        ((IPersistFile)link).Save(path, true);
        Marshal.ReleaseComObject(link);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr findData, int flags);
        void GetIDList(out IntPtr idl);
        void SetIDList(IntPtr idl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);
        void Resolve(IntPtr hwnd, int flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
