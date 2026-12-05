using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using G502Hub.Core.Device;
using G502Hub.Core.Onboard;
using G502Hub.Core.Services;
using Microsoft.Win32;

namespace G502Hub.App.ViewModels;

public sealed partial class MainViewModel
{
    public ObservableCollection<SlotItem> Slots { get; } = [];
    public ICommand BackupCommand { get; private set; } = null!;
    public ICommand RestoreCommand { get; private set; } = null!;
    public ICommand OpenBackupFolderCommand { get; private set; } = null!;
    public ICommand InitProfilesCommand { get; private set; } = null!;
    public ICommand CopyDebugInfoCommand { get; private set; } = null!;

    public string DeviceSummary => _info is null ? "Nicht verbunden"
        : $"{DeviceName}\nFirmware {Firmware}\nProfilformat {_info.ProfileFormat} · {_info.SectorCount} × {_info.SectorSize} B Onboard-Speicher";

    private void InitProfiles()
    {
        BackupCommand = new AsyncCommand(async _ =>
        {
            var path = await _session.BackupNowAsync();
            SetStatus("Backup gespeichert: " + path, "ok");
        }, ShowError, () => IsConnected);

        RestoreCommand = new AsyncCommand(async _ =>
        {
            var dlg = new OpenFileDialog { InitialDirectory = BackupService.BackupDir, Filter = "G502-Backup (*.json)|*.json" };
            if (dlg.ShowDialog() != true) return;
            if (MessageBox.Show("Das Backup wird in die Maus zurückgeschrieben (nur geänderte Sektoren). Fortfahren?",
                    "Backup wiederherstellen", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            var backup = BackupService.Load(dlg.FileName);
            var written = await _session.WriteAsync(d => BackupService.Restore(d, backup));
            await RefreshAsync();
            SetStatus(written.Count == 0 ? "Die Maus entsprach bereits dem Backup." : $"{written.Count} Sektoren wiederhergestellt.", "ok");
        }, ShowError, () => IsConnected);

        OpenBackupFolderCommand = new RelayCommand(() =>
        {
            System.IO.Directory.CreateDirectory(BackupService.BackupDir);
            Process.Start(new ProcessStartInfo("explorer.exe", BackupService.BackupDir) { UseShellExecute = true });
        });

        InitProfilesCommand = new AsyncCommand(async _ =>
        {
            if (MessageBox.Show(
                    "Die 5 Werksprofile werden in den Nutzerbereich der Maus kopiert (wie G HUB beim ersten Start). " +
                    "Vorher wird ein Vollbackup des Mausspeichers angelegt.\n\nDie jetzigen Nutzersektoren sind ungültig und werden " +
                    "von der Maus ohnehin nicht verwendet. Fortfahren?",
                    "Nutzerprofile einrichten", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            IsBusy = true;
            SetStatus("Richte Nutzerprofile ein …");
            await _session.WriteAsync(d => d.InitUserProfiles());
            await RefreshAsync();
            SetStatus("Nutzerprofile eingerichtet. Einstellungen werden jetzt in der Maus gespeichert.", "ok");
        }, ShowError, () => IsConnected && RomActive);

        CopyDebugInfoCommand = new RelayCommand(() => Clipboard.SetText(AboutText));
    }

    private void LoadSlots(Snapshot s)
    {
        Slots.Clear();
        if (s.UserDir is null) { Raise(nameof(DeviceSummary)); return; }
        int n = 0;
        foreach (var e in s.UserDir.Entries)
        {
            n++;
            var p = s.Profiles[e.Sector];
            var entry = e;
            SlotItem slot = null!;
            slot = new SlotItem
            {
                Number = n,
                Sector = e.Sector,
                IsValid = p.LooksValid,
                Activate = new AsyncCommand(async _ =>
                {
                    await _session.RunAsync(d => { d.SetCurrentProfile(entry.Sector); return true; });
                    await RefreshAsync();
                }, ShowError, () => slot.IsValid && !slot.IsActive),
                ToggleCycle = new AsyncCommand(async _ => await SetInCycleAsync(entry.Sector, slot.InCycle), ShowError, () => slot.IsValid),
                Rename = new AsyncCommand(async _ => await RenameAsync(entry.Sector, slot.Name), ShowError, () => slot.IsValid),
            };
            slot.Info = SlotInfo(p);
            slot.LedInfo = SlotLedInfo(p);
            slot.Name = p.Name ?? $"Profil {n}";
            slot.InCycle = e.Enabled;
            slot.IsActive = e.Sector == s.Current;
            slot.Actions = BuildSlotActions(slot, s.UserDir.Entries);
            Slots.Add(slot);
        }
        Raise(nameof(DeviceSummary));
    }

    private static string SlotInfo(Profile p) => p.LooksValid
        ? $"{p.ReportRateHz} Hz · {string.Join(" / ", p.DpiLevels().Select(l => l.Dpi))} DPI" : "Ungültig – wird von der Maus ignoriert";

    private static string SlotLedInfo(Profile p) => p.LooksValid ? $"DPI: {p.Leds[0].Describe()} · Logo: {p.Leds[1].Describe()}" : "";

    /// <summary>Refresh one slot card after its profile was saved.</summary>
    private void UpdateSlot(ushort sector, Profile p)
    {
        if (Slots.FirstOrDefault(x => x.Sector == sector) is not { } slot) return;
        slot.Info = SlotInfo(p);
        slot.LedInfo = SlotLedInfo(p);
    }

    private async Task SetInCycleAsync(ushort sector, bool enabled)
    {
        var current = _currentSector;
        await _session.WriteAsync(d =>
        {
            var dir = d.UserDirectory() ?? throw new InvalidOperationException("Kein Nutzerverzeichnis");
            int i = dir.Entries.FindIndex(e => e.Sector == sector);
            dir.Entries[i] = dir.Entries[i] with { Enabled = enabled };
            d.WriteDirectory(dir);
            if (current < G502.Rom) d.SetCurrentProfile(current); // a directory write can move the pointer
        });
        SetStatus(enabled ? "Profil ist jetzt im G9-Zyklus." : "Profil aus dem G9-Zyklus genommen.", "ok");
    }

    private async Task RenameAsync(ushort sector, string name)
    {
        await _session.WriteAsync(d =>
        {
            var p = d.ReadProfile(sector);
            p.Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            d.WriteProfile(sector, p);
        });
        if (sector == _currentSector && _working is not null) _working.Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        UpdateChips();
        SetStatus("Profil umbenannt.", "ok");
    }
}
