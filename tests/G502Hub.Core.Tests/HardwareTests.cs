using G502Hub.Core.Device;
using G502Hub.Core.Onboard;

namespace G502Hub.Core.Tests;

/// <summary>
/// Tests against a real, plugged-in G502 HERO. They write to the mouse, so they only run with
/// G502HUB_HARDWARE=1 (and G502 Hub closed); otherwise they return at once. Every test leaves
/// the active profile and DPI level as it found them.
/// </summary>
[Collection("hardware")]
public class HardwareTests
{
    private static bool Enabled => Environment.GetEnvironmentVariable("G502HUB_HARDWARE") == "1";

    /// <summary>Cleanup must not give up on one lost request: the mouse would be left changed.</summary>
    private static void Retry(Action action, int times = 8)
    {
        for (int i = 0; ; i++)
        {
            try { action(); return; }
            catch (Exception) when (i < times - 1) { Thread.Sleep(500); }
        }
    }

    [Fact]
    public void Factory_sectors_read_the_same_every_time()
    {
        if (!Enabled) return;
        using var dev = G502.Open();
        var reference = Enumerable.Range(0, 6).Select(n => dev.ReadSector((ushort)(G502.Rom + n))).ToList();
        for (int round = 0; round < 8; round++)
            for (int n = 0; n < 6; n++)
                Assert.Equal(reference[n], dev.ReadSector((ushort)(G502.Rom + n)));
    }

    [Fact]
    public void Switching_profiles_back_and_forth_answers_every_request()
    {
        if (!Enabled) return;
        using var dev = G502.Open();
        var start = dev.GetCurrentProfile();
        var other = dev.ReadDirectory().Entries.First(e => e.Sector != start && e.Enabled).Sector;
        try
        {
            for (int i = 0; i < 10; i++)
            {
                dev.SetCurrentProfile(other);
                Assert.Equal(other, dev.GetCurrentProfile());
                dev.SetCurrentProfile(start);
                Assert.Equal(start, dev.GetCurrentProfile());
            }
        }
        finally
        {
            Retry(() => dev.SetCurrentProfile(start));
        }
    }

    [Fact]
    public void Saving_the_active_profile_like_the_app_works_every_time()
    {
        if (!Enabled) return;
        using var dev = G502.Open();
        var sector = dev.GetCurrentProfile();
        Assert.True(sector < G502.Rom, "the mouse must run a user profile");
        int startLevel = dev.GetCurrentDpiIndex();
        var original = dev.ReadSector(sector);
        var other = dev.ReadDirectory().Entries.First(e => e.Sector != sector && e.Enabled).Sector;
        try
        {
            for (int i = 0; i < 10; i++)
            {
                var p = Profile.Decode(original);
                p.Dpi[1] = (ushort)(1600 + 50 * i);
                int level = i % p.DpiLevels().Count;
                // the app's save: write, then make the firmware reload the active profile
                dev.WriteProfile(sector, p);
                dev.ReloadCurrentProfile(level, other, p.DpiLevels().Count);

                var back = dev.ReadSector(sector);
                Assert.True(Crc16.IsValid(back), $"round {i}: CRC");
                Assert.Equal(p.Encode(), back);
                Assert.Equal(sector, dev.GetCurrentProfile());
                Assert.Equal(level, dev.GetCurrentDpiIndex());
                Assert.Equal(1600 + 50 * i, Profile.Decode(back).Dpi[1]);
            }
        }
        finally
        {
            Retry(() => dev.WriteSector(sector, original));
            Retry(() => dev.SetCurrentProfile(sector));
            Retry(() => dev.ReloadCurrentProfile(startLevel, other));
        }
        Assert.Equal(original, dev.ReadSector(sector));
    }

    [Fact]
    public void A_macro_written_to_a_free_sector_reads_back()
    {
        if (!Enabled) return;
        using var dev = G502.Open();
        var dir = dev.ReadDirectory();
        var profiles = dir.Entries.Select(e => dev.ReadProfile(e.Sector)).ToList();
        var free = dev.FreeMacroSectors(profiles);
        Assert.Contains((ushort)15, free);
        var original = dev.ReadSector(15);
        MacroStep[] steps =
        [
            new(MacroOp.KeyDown, 0x02, 0x0B), new(MacroOp.Delay, 40), new(MacroOp.KeyUp, 0x02, 0x0B), // H
            new(MacroOp.KeyDown, 0, 0x0C), new(MacroOp.Delay, 40), new(MacroOp.KeyUp, 0, 0x0C),         // i
        ];
        try
        {
            var binding = dev.WriteMacro(steps, [15]);
            Assert.Equal(15, binding.Page);
            Assert.Equal(steps.Append(new MacroStep(MacroOp.End)), dev.ReadMacro(binding));
        }
        finally
        {
            // back to the erased state (no valid CRC: the firmware ignores the sector)
            Retry(() => dev.WriteSector(15, original, allowBadCrc: !Crc16.IsValid(original)));
        }
        Assert.Equal(original, dev.ReadSector(15));
    }
}
