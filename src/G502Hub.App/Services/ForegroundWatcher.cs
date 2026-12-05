using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using G502Hub.Core.Rules;

namespace G502Hub.App.Services;

/// <summary>A program the user had in front recently, offered when adding a rule.</summary>
public sealed record RecentApp(string ExePath, string Name, string Title);

/// <summary>Which program and window are in front, and which programs run at all.</summary>
public static class ForegroundWatcher
{
    /// <summary>Windows parts that come to the front briefly (start menu, search, taskbar …).</summary>
    private static readonly HashSet<string> Shell = new(StringComparer.OrdinalIgnoreCase)
    {
        "ShellExperienceHost.exe", "StartMenuExperienceHost.exe", "SearchHost.exe", "SearchApp.exe", "LockApp.exe",
        "TextInputHost.exe", "ShellHost.exe", "ApplicationFrameHost.exe", "dwm.exe", "LogonUI.exe", "Taskmgr.exe",
    };

    private static readonly int OwnPid = Environment.ProcessId;

    /// <summary>The window in front; null when it is G502 Hub itself, a part of the Windows shell
    /// or cannot be read. Rules then keep their state.</summary>
    public static ForegroundApp? Current()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return null;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == OwnPid) return null;
        var path = ProcessPath(pid);
        if (path is null || Shell.Contains(Path.GetFileName(path))) return null;
        var sb = new StringBuilder(512);
        GetWindowTextW(hwnd, sb, sb.Capacity);
        return new ForegroundApp(path, sb.ToString());
    }

    /// <summary>Paths of all running programs (those this user may query).</summary>
    public static List<string> RunningPaths()
    {
        var paths = new List<string>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (p.Id is 0 or 4) continue;
                if (ProcessPath((uint)p.Id) is { } path) paths.Add(path);
            }
        }
        return paths;
    }

    /// <summary>A readable program name: the file description ("Mozilla Firefox"), else the file name.</summary>
    public static string DisplayName(string exePath)
    {
        try
        {
            var d = FileVersionInfo.GetVersionInfo(exePath).FileDescription?.Trim();
            if (!string.IsNullOrEmpty(d) && d.Length <= 60) return d;
        }
        catch (Exception) { /* no version info */ }
        return Path.GetFileNameWithoutExtension(exePath);
    }

    private static string? ProcessPath(uint pid)
    {
        var h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally { CloseHandle(h); }
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder text, int max);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(IntPtr process, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
}
