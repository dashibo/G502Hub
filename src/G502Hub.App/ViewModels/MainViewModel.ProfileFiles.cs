using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Input;
using G502Hub.Core.Device;
using G502Hub.Core.Onboard;
using Microsoft.Win32;

namespace G502Hub.App.ViewModels;

/// <summary>A menu entry of a slot card's "Mehr" menu.</summary>
public sealed record SlotAction(string Label, string Tooltip, ICommand Command);

/// <summary>Export, import, copy and factory reset of single profile slots.</summary>
public sealed partial class MainViewModel
{
    private static string ProfileFilter => L("G502-Profil (*.g502profile)|*.g502profile");

    private List<SlotAction> BuildSlotActions(SlotItem slot, IReadOnlyList<DirEntry> entries)
    {
        var actions = new List<SlotAction>
        {
            new(L("Als Datei exportieren …"), L("Das Profil als Datei speichern, z. B. zum Teilen oder als Sicherung"),
                new AsyncCommand(_ => ExportAsync(slot), ShowError, () => slot.IsValid)),
            new(L("Aus Datei importieren …"), L("Ein gespeichertes Profil in diesen Slot laden (überschreibt ihn)"),
                new AsyncCommand(_ => ImportAsync(slot), ShowError)),
        };
        foreach (var target in entries.Where(e => e.Sector != slot.Sector))
        {
            var t = target;
            int number = entries.ToList().IndexOf(t) + 1;
            actions.Add(new(L("Kopieren nach Slot {0}", number), L("Dieses Profil in Slot {0} kopieren (überschreibt ihn)", number),
                new AsyncCommand(_ => CopyAsync(slot, t.Sector, number), ShowError, () => slot.IsValid)));
        }
        actions.Add(new(L("Auf Werkseinstellung zurücksetzen"), L("Den Slot wieder mit dem Werksprofil füllen"),
            new AsyncCommand(_ => ResetAsync(slot), ShowError)));
        return actions;
    }

    private static bool Confirm(string text, string title) =>
        MessageBox.Show(text, title, MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;

    private async Task ExportAsync(SlotItem slot)
    {
        var dlg = new SaveFileDialog { Filter = ProfileFilter, FileName = $"{slot.Name}.g502profile" };
        if (dlg.ShowDialog() != true) return;
        var sector = await _session.RunAsync(d => d.ReadSector(slot.Sector, verify: true));
        var json = new JsonObject
        {
            ["format"] = "g502hub-profile",
            ["version"] = 1,
            ["device"] = "046D:C08B",
            ["profile_format"] = _info?.ProfileFormat ?? 2,
            ["name"] = slot.Name,
            ["sector"] = Convert.ToHexString(sector).ToLowerInvariant(),
        };
        await File.WriteAllTextAsync(dlg.FileName, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        SetStatus(L("Profil „{0}“ exportiert: {1}", slot.Name, Path.GetFileName(dlg.FileName)), "ok");
    }

    private async Task ImportAsync(SlotItem slot)
    {
        var dlg = new OpenFileDialog { Filter = ProfileFilter };
        if (dlg.ShowDialog() != true) return;
        var node = JsonNode.Parse(await File.ReadAllTextAsync(dlg.FileName)) as JsonObject;
        if (node?["format"]?.GetValue<string>() != "g502hub-profile")
            throw new InvalidDataException(L("Das ist keine G502-Hub-Profildatei."));
        if (node["profile_format"]?.GetValue<int>() is int pf && _info is not null && pf != _info.ProfileFormat)
            throw new InvalidDataException(L("Die Datei stammt von einer Maus mit anderem Profilformat."));
        var data = Convert.FromHexString(node["sector"]!.GetValue<string>());
        if (_info is not null && data.Length != _info.SectorSize)
            throw new InvalidDataException(L("Die Profildatei hat die falsche Größe."));
        var profile = Profile.Decode(data);
        if (!profile.LooksValid) throw new InvalidDataException(L("Die Profildatei ist beschädigt."));
        if (!IsLeftClick(profile.Buttons[0])) profile.Buttons[0] = MouseButtonBinding.Button(0); // never import an unusable mouse
        if (!Confirm(L("Slot {0} („{1}“) wird mit „{2}“ überschrieben. Fortfahren?", slot.Number, slot.Name, node["name"]), L("Profil importieren"))) return;
        await WriteSlotAsync(slot.Sector, profile.Encode());
        SetStatus(L("Profil in Slot {0} importiert.", slot.Number), "ok");
    }

    private async Task CopyAsync(SlotItem source, ushort target, int targetNumber)
    {
        if (!Confirm(L("Slot {0} wird mit einer Kopie von „{1}“ überschrieben. Fortfahren?", targetNumber, source.Name), L("Profil kopieren"))) return;
        var data = await _session.RunAsync(d => d.ReadSector(source.Sector, verify: true));
        await WriteSlotAsync(target, data);
        SetStatus(L("„{0}“ nach Slot {1} kopiert.", source.Name, targetNumber), "ok");
    }

    private async Task ResetAsync(SlotItem slot)
    {
        if (!Confirm(L("Slot {0} („{1}“) bekommt wieder das Werksprofil {0}: DPI, Tasten, Beleuchtung und Name gehen verloren. Fortfahren?", slot.Number, slot.Name), L("Werkseinstellung"))) return;
        var rom = await _session.RunAsync(d => d.ReadSector((ushort)(G502.Rom + slot.Number), verify: true));
        await WriteSlotAsync(slot.Sector, Crc16.Seal(rom));
        SetStatus(L("Slot {0} auf Werkseinstellung zurückgesetzt.", slot.Number), "ok");
    }

    /// <summary>Write a whole profile sector; reload it if it is the active one; then refresh.</summary>
    private async Task WriteSlotAsync(ushort sector, byte[] data)
    {
        IsBusy = true;
        _saving = true;
        try
        {
            await _session.WriteAsync(d =>
            {
                d.WriteSector(sector, data);
                if (d.GetCurrentProfile() == sector) d.ReloadCurrentProfile();
            });
        }
        finally
        {
            _saving = false;
            _ignoreProfileEventsUntil = Environment.TickCount64 + 1500;
        }
        await RefreshAsync();
    }
}
