using System.Text.Json;
using System.Text.Json.Nodes;
using G502Hub.Core.Device;
using G502Hub.Core.Onboard;

namespace G502Hub.Core.Services;

/// <summary>
/// Full dumps of the onboard memory and restoring them. The JSON layout matches the
/// Linux g502-hub backups, so a dump made there can be restored here and vice versa.
/// </summary>
public static class BackupService
{
    public static string BackupDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "G502Hub", "backups");

    public sealed record Backup(int SectorSize, ushort CurrentProfile, IReadOnlyDictionary<ushort, byte[]> Sectors);

    public static JsonObject Dump(G502 dev)
    {
        using var _ = DeviceLock.Acquire();
        var info = dev.GetOnboardInfo();
        var sectors = new JsonObject();
        var list = Enumerable.Range(0, info.SectorCount)
            .Concat(Enumerable.Range(G502.Rom, info.RomProfileCount + 1));
        foreach (var s in list)
        {
            // A matching CRC proves a single read; sectors without one (ROM, unused) are read twice
            var data = dev.ReadSector((ushort)s);
            if (!Crc16.IsValid(data)) data = dev.ReadSector((ushort)s, verify: true);
            sectors[$"0x{s:X4}"] = Convert.ToHexString(data).ToLowerInvariant();
        }
        return new JsonObject
        {
            ["created"] = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz"),
            ["name"] = dev.Name(),
            ["firmware"] = new JsonArray(dev.Firmware().Select(f => (JsonNode)f.Version).ToArray()),
            ["mode"] = dev.GetMode(),
            ["current_profile"] = dev.GetCurrentProfile(),
            ["sector_size"] = info.SectorSize,
            ["sectors"] = sectors,
        };
    }

    /// <summary>Save a dump. Without a path it goes to the backup folder, unless the newest
    /// backup there already holds the same memory (then that file is returned).</summary>
    public static string Save(JsonObject data, string? path = null)
    {
        if (path is null)
        {
            Directory.CreateDirectory(BackupDir);
            var latest = new DirectoryInfo(BackupDir).GetFiles("onboard-*.json").OrderByDescending(f => f.Name).FirstOrDefault();
            try
            {
                if (latest is not null && JsonNode.Parse(File.ReadAllText(latest.FullName))?["sectors"]?.ToJsonString() == data["sectors"]!.ToJsonString())
                    return latest.FullName;
            }
            catch (Exception) { /* unreadable old file: write a new one */ }
            path = Path.Combine(BackupDir, $"onboard-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        }
        File.WriteAllText(path, data.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return path;
    }

    public static Backup Load(string path)
    {
        var node = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var sectors = node["sectors"]!.AsObject().ToDictionary(
            kv => Convert.ToUInt16(kv.Key, 16), kv => Convert.FromHexString(kv.Value!.GetValue<string>()));
        var current = node["current_profile"]?.GetValue<int>() ?? 0;
        return new Backup(node["sector_size"]!.GetValue<int>(), (ushort)current, sectors);
    }

    /// <summary>Write back every user sector that differs from the backup, directory last.</summary>
    public static List<ushort> Restore(G502 dev, Backup backup)
    {
        using var _ = DeviceLock.Acquire();
        var info = dev.GetOnboardInfo();
        if (backup.SectorSize != info.SectorSize)
            throw new InvalidDataException(L("Das Backup stammt von einer Maus mit anderer Sektorgröße"));
        // The factory sectors never change: if they differ, the backup was read wrongly
        foreach (var (rom, bytes) in backup.Sectors.Where(kv => kv.Key >= G502.Rom))
            if (!dev.ReadSector(rom, verify: true).AsSpan().SequenceEqual(bytes))
                throw new InvalidDataException(L("Backup ist fehlerhaft (Werkssektor 0x{0:X4} stimmt nicht) und wird nicht zurückgeschrieben.", rom));
        var user = backup.Sectors.Keys.Where(s => s < info.SectorCount).OrderBy(s => s).ToList();
        var order = user.Where(s => s != 0).Append((ushort)0).Where(user.Contains);
        var written = new List<ushort>();
        foreach (var sector in order)
        {
            var want = backup.Sectors[sector];
            if (dev.ReadSector(sector).AsSpan().SequenceEqual(want)) continue;
            // Erased sectors in the backup have no valid CRC; restore them as they were
            dev.WriteSector(sector, want, allowBadCrc: !Crc16.IsValid(want));
            written.Add(sector);
        }
        if (written.Count > 0 && backup.CurrentProfile != 0) dev.SetCurrentProfile(backup.CurrentProfile);
        return written;
    }
}
