using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using G502Hub.App.Services;
using G502Hub.Core.Services;

namespace G502Hub.App.ViewModels;

/// <summary>Einstellungen › Installation and Updates.</summary>
public sealed partial class MainViewModel
{
    private ReleaseInfo? _update;
    private string _updateText = "";
    private bool _checkingUpdate, _desktopShortcut;

    /// <summary>The app should quit (after installing or updating, the new copy takes over).</summary>
    public event Action? ExitRequested;

    public ICommand InstallCommand { get; private set; } = null!;
    public ICommand UninstallCommand { get; private set; } = null!;
    public ICommand CheckUpdateCommand { get; private set; } = null!;
    public ICommand InstallUpdateCommand { get; private set; } = null!;
    public ICommand OpenReleaseCommand { get; private set; } = null!;

    public string AppVersion => $"Version {Installer.VersionText}";

    public string InstallText =>
        Installer.RunningInstalled ? $"Installiert in {Installer.InstallDir}. Im Startmenü als „G502 Hub“; entfernen über Windows-Einstellungen › Apps oder hier."
        : !Installer.IsSingleFile ? "Entwickler-Build: Installieren geht nur mit der fertigen EXE (dist\\G502Hub.exe)."
        : Installer.IsInstalled ? $"Läuft gerade portabel aus {Path.GetDirectoryName(Environment.ProcessPath)}. Eine installierte Kopie gibt es schon in {Installer.InstallDir}."
        : $"Läuft gerade portabel aus {Path.GetDirectoryName(Environment.ProcessPath)}. Installieren legt eine Kopie für dein Benutzerkonto an (ohne Admin-Rechte), mit Eintrag im Startmenü und unter Windows-Einstellungen › Apps.";

    public bool CanInstall => Installer.IsSingleFile && !Installer.RunningInstalled;
    public bool CanUninstall => Installer.IsInstalled;
    public string InstallButtonText => Installer.IsInstalled ? "Installierte Kopie durch diese ersetzen" : "Installieren";
    public bool DesktopShortcut { get => _desktopShortcut; set => Set(ref _desktopShortcut, value); }

    public bool CheckUpdates
    {
        get => Settings.CheckUpdates;
        set
        {
            Settings.CheckUpdates = value;
            SaveSettings(nameof(CheckUpdates));
            if (value) _ = CheckForUpdateAsync(quiet: false);
        }
    }

    public bool HasUpdateRepo => Updater.Repo is not null;
    public string UpdateSourceText => Updater.Repo is { } r
        ? $"Fragt bei github.com/{r} nach der neuesten Version – einmal am Tag beim Start. Dabei wird nichts über dich oder deinen PC gesendet."
        : "Diese Version kennt kein GitHub-Repository (in Directory.Build.props unter UpdateRepo eintragen und neu bauen).";
    public string UpdateText { get => _updateText; private set => Set(ref _updateText, value); }
    public bool UpdateAvailable => _update is not null;
    public string UpdateBannerText => _update is null ? "" : $"G502 Hub {_update.Version.ToString(3)} ist da (du hast {Installer.VersionText}).";

    private void InitUpdates()
    {
        Updater.CleanUpOld();
        if (Installer.RunningInstalled && Installer.IsInstalled)
            try { Installer.Register(); } catch (Exception) { /* the Apps entry shows an old version number */ }

        InstallCommand = new RelayCommand(_ => Install(), _ => CanInstall);
        UninstallCommand = new RelayCommand(_ =>
        {
            // the uninstaller asks, then ends this instance and removes the files
            Process.Start(new ProcessStartInfo(Installer.InstalledExe, "--uninstall") { UseShellExecute = false });
        }, _ => CanUninstall);
        CheckUpdateCommand = new AsyncCommand(_ => CheckForUpdateAsync(quiet: false), ShowError, () => HasUpdateRepo && !_checkingUpdate);
        InstallUpdateCommand = new AsyncCommand(_ => InstallUpdateAsync(), ShowError, () => _update is not null && !_checkingUpdate);
        OpenReleaseCommand = new RelayCommand(_ =>
        {
            if (_update?.PageUrl is { Length: > 0 } url && url.StartsWith("https://github.com/", StringComparison.Ordinal))
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }, _ => _update is not null);

        if (Settings.CheckUpdates && HasUpdateRepo &&
            (Settings.LastUpdateCheck is not { } last || DateTime.Now - last > TimeSpan.FromHours(20)))
            _ = CheckForUpdateAsync(quiet: true);
    }

    private void Install()
    {
        bool replace = Installer.IsInstalled;
        if (MessageBox.Show(
                (replace ? "Die installierte Kopie wird durch diese Version ersetzt." : $"G502 Hub wird nach {Installer.InstallDir} installiert.") +
                "\n\nDanach startet die installierte Kopie und diese hier beendet sich. Die Datei, die du gerade gestartet hast, kannst du danach löschen.",
                "G502 Hub installieren", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        try
        {
            Installer.Install(DesktopShortcut); // the installed copy is not running: only one instance can
        }
        catch (Exception e) { ShowError(e); return; }
        Process.Start(new ProcessStartInfo(Installer.InstalledExe, $"--wait-pid {Environment.ProcessId}") { UseShellExecute = false });
        ExitRequested?.Invoke();
    }

    private async Task CheckForUpdateAsync(bool quiet)
    {
        if (_checkingUpdate || !HasUpdateRepo) return;
        _checkingUpdate = true;
        if (!quiet) UpdateText = "Frage GitHub …";
        try
        {
            var latest = await Updater.LatestAsync();
            Settings.LastUpdateCheck = DateTime.Now;
            SaveSettings(nameof(CheckUpdates));
            _update = latest is not null && Releases.IsNewer(latest.Version, Updater.Current) ? latest : null;
            UpdateText = _update is { } u
                ? $"Version {u.Version.ToString(3)} ist verfügbar." + (u.ExeUrl is null ? " (Das Release enthält noch keine EXE.)" : "")
                : latest is null ? "Auf GitHub gibt es noch kein Release." : $"Du hast die neueste Version ({Installer.VersionText}).";
            if (_update is not null && quiet) SetStatus(UpdateBannerText + " Unter Einstellungen › Updates aktualisieren.", "ok");
        }
        catch (Exception e)
        {
            if (!quiet) UpdateText = "Update-Prüfung fehlgeschlagen: " + e.Message;
        }
        finally
        {
            _checkingUpdate = false;
            Raise(nameof(UpdateAvailable), nameof(UpdateBannerText));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private async Task InstallUpdateAsync()
    {
        if (_update is not { } u) return;
        if (MessageBox.Show($"G502 Hub wird auf Version {u.Version.ToString(3)} aktualisiert und danach neu gestartet. Deine Einstellungen bleiben erhalten.",
                "Update", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        _checkingUpdate = true;
        try
        {
            var progress = new Progress<int>(p => UpdateText = $"Lade Version {u.Version.ToString(3)} … {p} %");
            var exe = await Updater.DownloadAndReplaceAsync(u, progress);
            UpdateText = "Update geladen und geprüft – starte neu …";
            Process.Start(new ProcessStartInfo(exe, $"--wait-pid {Environment.ProcessId}") { UseShellExecute = false });
            ExitRequested?.Invoke();
        }
        catch (Exception e)
        {
            UpdateText = "Update fehlgeschlagen: " + e.Message;
        }
        finally { _checkingUpdate = false; }
    }
}
