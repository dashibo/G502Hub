using System.Windows;

namespace G502Hub.App;

public partial class App : Application
{
    private const string ShowEventName = @"Local\G502Hub.Show";
    private const string ExitEventName = @"Local\G502Hub.Exit";
    private static Mutex? _single;
    private EventWaitHandle? _showSignal;

    /// <summary>
    /// Only one instance may talk to the mouse. A second start just brings the running one to
    /// the front. "--tray" (used by autostart) starts hidden in the notification area.
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        // after installing or updating, the new copy waits until the old one has quit
        int wait = Array.IndexOf(e.Args, "--wait-pid");
        if (wait >= 0 && wait + 1 < e.Args.Length && int.TryParse(e.Args[wait + 1], out var pid))
        {
            try { using var old = System.Diagnostics.Process.GetProcessById(pid); old.WaitForExit(30_000); }
            catch (ArgumentException) { /* already gone */ }
        }

        _single = new Mutex(true, @"Local\G502Hub.App", out bool first);
        if (e.Args.Contains("--uninstall")) { Uninstall(first); return; }
        if (!first)
        {
            // "--exit" quits the running instance cleanly (it finishes saving and hands back the LEDs)
            var name = e.Args.Contains("--exit") ? ExitEventName : ShowEventName;
            try { EventWaitHandle.OpenExisting(name).Set(); } catch { /* not ready yet */ }
            Shutdown();
            return;
        }
        if (e.Args.Contains("--exit")) { Shutdown(); return; } // nothing is running
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown; // the window may be hidden in the tray

        var window = new MainWindow();
        MainWindow = window;
        bool tray = e.Args.Contains("--tray") && window.StartHidden;
        if (!tray) window.Show();

        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var listener = new Thread(() =>
        {
            while (_showSignal.WaitOne())
                Dispatcher.BeginInvoke(window.ShowFromTray);
        }) { IsBackground = true, Name = "show signal" };
        listener.Start();

        var exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
        new Thread(() => { if (exitSignal.WaitOne()) Dispatcher.BeginInvoke(window.ExitApp); })
            { IsBackground = true, Name = "exit signal" }.Start();
    }

    /// <summary>"--uninstall", from Windows Settings › Apps or the button in the app.</summary>
    private void Uninstall(bool first)
    {
        if (MessageBox.Show("G502 Hub deinstallieren?\n\nDie Maus arbeitet danach mit den Profilen weiter, die in ihr gespeichert sind.",
                "G502 Hub deinstallieren", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
        {
            Shutdown();
            return;
        }
        if (!first)
        {
            // the running app finishes saving, hands back the LEDs and quits
            try { EventWaitHandle.OpenExisting(ExitEventName).Set(); } catch { /* not listening */ }
            try { _single!.WaitOne(30_000); } catch (AbandonedMutexException) { /* it has gone */ }
        }
        bool removeData = MessageBox.Show(
            $"Auch deine Einstellungen, Regeln, Makros und Backups löschen?\n\n{Services.Installer.DataDir}\n\n„Nein“ behält sie, falls du G502 Hub später wieder installierst.",
            "G502 Hub deinstallieren", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        try
        {
            Services.Installer.Uninstall(removeData);
            MessageBox.Show("G502 Hub wurde entfernt.", "G502 Hub deinstallieren", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Deinstallieren fehlgeschlagen: " + ex.Message, "G502 Hub deinstallieren", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        Shutdown();
    }
}
