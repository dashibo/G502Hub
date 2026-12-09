using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace G502Hub.App.Services;

/// <summary>
/// "Start with Windows" as a task in the Task Scheduler: it starts the app 5 seconds after you
/// sign in, needs no admin rights and also runs on battery. An entry under HKCU\...\Run (used up
/// to 0.5.1) was skipped by Windows at sign-in on some PCs without any reason in its logs, so an
/// old Run entry is turned into the task: by the app when it starts and by Setup on an update.
/// The app, Setup ("--autostart on|off|refresh") and the uninstaller all use this class.
/// </summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "G502Hub";

    /// <summary>One task per Windows user: task names are shared by all users of the PC.</summary>
    public static string TaskName => $"G502Hub Autostart ({Environment.UserName})";

    public static bool IsOn => TaskExists() || RunEntryExe() is not null;

    public static void Enable(string exePath)
    {
        CreateTask(exePath);
        RemoveRunEntry();
    }

    public static void Disable()
    {
        if (TaskExists()) Schtasks("/Delete", "/TN", TaskName, "/F");
        RemoveRunEntry();
    }

    /// <summary>On app start: an old Run entry becomes the task, for the EXE it named.</summary>
    public static void MigrateRunEntry()
    {
        if (RunEntryExe() is { } exe && File.Exists(exe)) Enable(exe);
    }

    /// <summary>For Setup after an update: if autostart is on, point it at this EXE.</summary>
    public static void Refresh(string exePath)
    {
        if (IsOn) Enable(exePath);
    }

    /// <summary>"--autostart on|off|refresh", run by Setup with the installed EXE; returns the exit code.</summary>
    public static int RunCommand(string? command, string exePath)
    {
        try
        {
            switch (command)
            {
                case "on": Enable(exePath); return 0;
                case "off": Disable(); return 0;
                case "refresh": Refresh(exePath); return 0;
                default: return 2;
            }
        }
        catch (Exception e)
        {
            Trace.WriteLine("autostart: " + e.Message);
            return 1;
        }
    }

    // ---------------------------------------------------------------- task

    private static bool TaskExists() => Schtasks("/Query", "/TN", TaskName).Code == 0;

    private static void CreateTask(string exePath)
    {
        var sid = WindowsIdentity.GetCurrent().User?.Value ?? throw new InvalidOperationException("No user SID.");
        static string X(string s) => SecurityElement.Escape(s);
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Author>G502 Hub</Author>
                <Description>{X(L("Startet G502 Hub nach der Anmeldung im Infobereich."))}</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{sid}</UserId>
                  <Delay>PT5S</Delay>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{sid}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>LeastPrivilege</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <WakeToRun>false</WakeToRun>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{X(exePath)}</Command>
                  <Arguments>--tray</Arguments>
                  <WorkingDirectory>{X(Path.GetDirectoryName(exePath)!)}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
        var file = Path.Combine(Path.GetTempPath(), $"G502Hub-autostart-{Environment.ProcessId}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode); // schtasks wants UTF-16 for /XML
            var (code, output) = Schtasks("/Create", "/TN", TaskName, "/XML", file, "/F");
            if (code != 0) throw new InvalidOperationException(L("Autostart konnte nicht eingerichtet werden: {0}", output.Trim()));
        }
        finally
        {
            try { File.Delete(file); } catch (IOException) { }
        }
    }

    private static (int Code, string Output) Schtasks(params string[] args)
    {
        var psi = new ProcessStartInfo("schtasks.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        if (!p.WaitForExit(20_000)) { try { p.Kill(); } catch (InvalidOperationException) { } return (-1, "timeout"); }
        return (p.ExitCode, output);
    }

    // ---------------------------------------------------------------- old Run entry

    private static string? RunEntryExe()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        if (key?.GetValue(RunName) is not string cmd) return null;
        var t = cmd.Trim();
        if (!t.StartsWith('"')) return t.Split(' ')[0];
        int end = t.IndexOf('"', 1);
        return end > 1 ? t[1..end] : null;
    }

    private static void RemoveRunEntry()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(RunName, throwOnMissingValue: false);
    }
}
