using System.Text.Json.Nodes;
using G502Hub.Core.Device;
using G502Hub.Core.Hidpp;
using G502Hub.Core.Onboard;
using G502Hub.Core.Services;

namespace G502Hub.Core.Tests;

/// <summary>
/// The device layer against a simulated mouse that reproduces the real G502's quirks.
/// Each test is a situation that broke on the real hardware during development.
/// </summary>
public class DeviceProtocolTests
{
    private static readonly byte[] Profile1 = LoadFixtureSector(0x0001);

    private static byte[] LoadFixtureSector(ushort sector)
    {
        var node = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "onboard-c08b.json")))!;
        return Convert.FromHexString(node["sectors"]![$"0x{sector:X4}"]!.GetValue<string>());
    }

    private static (FakeG502 Fake, G502 Dev) Mouse()
    {
        var fake = FakeG502.WithProfiles(n =>
        {
            var p = Profile.Decode(Profile1);
            p.Dpi[0] = (ushort)(400 * n); // make every profile distinct
            var rom = p.Encode();
            rom[^2] = 0xFF; rom[^1] = 0xFF;  // ROM sectors carry no CRC
            return rom;
        });
        return (fake, new G502(new HidppTransport(fake)));
    }

    [Fact]
    public void Reads_stay_exact_when_the_mouse_answers_twice()
    {
        var (fake, dev) = Mouse();
        using var _ = dev;
        fake.ReplyDelayMs = 6;
        fake.DuplicateReplyChance = 1.0; // every reply arrives twice, the copy right after the next request
        for (ushort s = 0; s < 6; s++)
            Assert.Equal(fake.User[s], dev.ReadSector(s));
        Assert.Equal(fake.Rom[0x0101], dev.ReadSector(0x0101));
    }

    [Fact]
    public void A_late_copy_of_a_reply_never_answers_the_next_request()
    {
        var (fake, dev) = Mouse();
        using var _ = dev;
        fake.ReplyDelayMs = 6;
        fake.DuplicateReplyChance = 0.5;
        var expected = Enumerable.Range(0, 30).Select(i => fake.User[1 + i % 5]).ToList();
        var got = Enumerable.Range(0, 30).Select(i => dev.ReadSector((ushort)(1 + i % 5))).ToList();
        Assert.Equal(expected, got);
    }

    [Fact]
    public void Reads_and_saves_work_while_the_mouse_answers_one_request_late()
    {
        var (fake, dev) = Mouse();
        using var _ = dev;
        dev.GetMode(); // resolve the feature index first
        fake.Lag = true;
        for (ushort s = 1; s < 4; s++)
            Assert.Equal(fake.User[s], dev.ReadSector(s));
        var p = Profile.Decode(fake.User[1]);
        p.Dpi[1] = 1750;
        dev.WriteProfile(1, p);
        Assert.Equal(p.Encode(), fake.User[1]);
    }

    [Fact]
    public void Switching_profiles_does_not_lose_the_next_request()
    {
        var (fake, dev) = Mouse();
        using var _ = dev;
        // setCurrentProfile is echoed after ~30 ms and requests in between are dropped
        for (int i = 0; i < 20; i++)
        {
            dev.SetCurrentProfile((ushort)(i % 2 == 0 ? 2 : 1));
            Assert.Equal(i % 2 == 0 ? 2 : 1, dev.GetCurrentProfile());
        }
        Assert.Equal(0, fake.Dropped);
    }

    [Fact]
    public void Saving_the_active_profile_repeatedly_works_like_the_app_does()
    {
        var (fake, dev) = Mouse();
        using var _ = dev;
        fake.DuplicateReplyChance = 0.2;
        for (int i = 0; i < 15; i++)
        {
            var p = dev.ReadProfile(1);
            p.Dpi[1] = (ushort)(1600 + 50 * i);
            p.DefaultDpiIndex = (byte)(i % 4);
            dev.WriteProfile(1, p);
            dev.ReloadCurrentProfile(i % 4, otherSector: 2, levelCount: 4);

            Assert.True(Crc16.IsValid(fake.User[1]), $"round {i}: CRC");
            Assert.Equal(p.Encode(), fake.User[1]);
            Assert.Equal(1, fake.CurrentProfile);
            Assert.Equal(i % 4, fake.DpiIndex);
        }
    }

    [Fact]
    public void A_lost_chunk_reply_restarts_the_sector_instead_of_shifting_it()
    {
        var (fake, dev) = Mouse();
        using var _ = dev;
        var p = Profile.Decode(fake.User[1]);
        p.Dpi[1] = 1850;
        var want = p.Encode();
        bool lost = false;
        // the 13th chunk is stored, but its reply never comes (once)
        fake.LoseReply = (idx, fn, _) =>
        {
            if (idx != 12 || fn != 7 || lost || fake.WriteChunkLog.LastOrDefault() != 13) return false;
            return lost = true;
        };
        dev.WriteSector(1, want);
        Assert.True(lost);
        Assert.Equal(want, fake.User[1]);
    }

    [Fact]
    public void The_simulation_shows_the_corruption_a_chunk_retry_causes()
    {
        // What other tools did: resend just the chunk whose reply was lost. The sector ends up
        // with that chunk twice and the rest shifted by 16 bytes, as found on the real mouse.
        var (fake, dev) = Mouse();
        using var _ = dev;
        var data = fake.User[1];
        dev.Hidpp.Request(12, 6, [0, 1, 0, 0, 0, 255]);
        for (int off = 0; off < 255; off += 16)
        {
            var chunk = Enumerable.Repeat((byte)0xFF, 16).ToArray();
            data.AsSpan(off, Math.Min(16, 255 - off)).CopyTo(chunk);
            dev.Hidpp.Request(12, 7, chunk);
            if (off == 192) dev.Hidpp.Request(12, 7, chunk); // the naive retry
        }
        try { dev.Hidpp.Request(12, 8, echoMs: 50); } catch (HidppException e) when (e.Code == 4) { }
        Assert.False(Crc16.IsValid(fake.User[1]));
        Assert.Equal(data.AsSpan(208, 16).ToArray(), fake.User[1].AsSpan(224, 16).ToArray());
    }

    [Fact]
    public void A_chunk_the_busy_mouse_ignores_makes_the_write_start_over()
    {
        var (fake, dev) = Mouse();
        using var _ = dev;
        var p = Profile.Decode(fake.User[2]);
        p.Dpi[0] = 900;
        var want = p.Encode();
        bool dropped = false;
        fake.DropRequest = (idx, fn, _) =>
        {
            if (idx != 12 || fn != 7 || dropped || fake.WriteChunkLog.LastOrDefault() != 5) return false;
            return dropped = true; // the 6th chunk never reaches the mouse
        };
        dev.WriteSector(2, want);
        Assert.True(dropped);
        Assert.Equal(want, fake.User[2]);
    }

    [Fact]
    public void A_write_that_keeps_failing_leaves_the_sector_untouched()
    {
        var (fake, dev) = Mouse();
        using var _ = dev;
        dev.WriteSector(3, fake.User[3]); // fills the mouse's write buffer with sector 3
        var before = (byte[])fake.User[1].Clone();
        var p = Profile.Decode(before);
        p.Dpi[1] = 2050;
        // the mouse never takes the 7th chunk, on every attempt
        fake.DropRequest = (idx, fn, _) => idx == 12 && fn == 7 && fake.WriteChunkLog.LastOrDefault() == 6;
        Assert.ThrowsAny<Exception>(() => dev.WriteSector(1, p.Encode()));
        // nothing may be committed: no mix of new chunks and the buffer's old ones
        Assert.Equal(before, fake.User[1]);
    }

    [Fact]
    public void Restoring_a_backup_with_wrong_factory_sectors_is_refused()
    {
        var (fake, dev) = Mouse();
        using var _ = dev;
        var sectors = new Dictionary<ushort, byte[]>();
        for (ushort s = 0; s < 6; s++) sectors[s] = (byte[])fake.User[s].Clone();
        sectors[0x0101] = (byte[])fake.Rom[0x0101].Clone();
        sectors[0x0101][0] ^= 0xFF; // read wrongly when the backup was made
        sectors[1][3] ^= 0x01;      // would be written back otherwise
        var bad = new BackupService.Backup(255, 1, sectors);
        var before = (byte[])fake.User[1].Clone();
        Assert.Throws<InvalidDataException>(() => BackupService.Restore(dev, bad));
        Assert.Equal(before, fake.User[1]);
    }

    [Fact]
    public void Initialising_user_profiles_copies_rom_and_seals_it()
    {
        var (fake, dev) = Mouse();
        using var _ = dev;
        for (int s = 0; s < 6; s++) fake.User[s] = FakeG502.Filled(0x00); // erased user area
        fake.CurrentProfile = 0x0101;
        dev.InitUserProfiles();
        for (ushort n = 1; n <= 5; n++)
        {
            Assert.True(Crc16.IsValid(fake.User[n]));
            Assert.Equal(fake.Rom[(ushort)(0x0100 + n)].AsSpan(0, 253).ToArray(), fake.User[n].AsSpan(0, 253).ToArray());
        }
        Assert.Equal(5, ProfileDirectory.Decode(fake.User[0])!.Entries.Count);
        Assert.Equal(1, fake.CurrentProfile);
    }
}
