using System.Text;
using System.Text.Json.Nodes;
using G502Hub.Core.Device;
using G502Hub.Core.Onboard;

namespace G502Hub.Core.Tests;

public class OnboardTests
{
    private static Dictionary<ushort, byte[]> LoadFixture(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        var node = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        return node["sectors"]!.AsObject().ToDictionary(
            kv => Convert.ToUInt16(kv.Key, 16), kv => Convert.FromHexString(kv.Value!.GetValue<string>()));
    }

    [Fact]
    public void Crc16_matches_CCITT_FALSE_check_value()
    {
        Assert.Equal(0x29B1, Crc16.Compute(Encoding.ASCII.GetBytes("123456789")));
    }

    [Fact]
    public void Profiles_of_a_real_c08b_round_trip_byte_exact()
    {
        var sectors = LoadFixture("onboard-c08b.json");
        int checkedCount = 0;
        foreach (var (sector, data) in sectors.Where(s => s.Key is >= 1 and <= 5))
        {
            if (!Crc16.IsValid(data)) continue;
            var p = Profile.Decode(data);
            Assert.True(p.LooksValid, $"sector {sector:X4}");
            Assert.Equal(data, p.Encode());
            checkedCount++;
        }
        Assert.True(checkedCount > 0);
    }

    [Fact]
    public void Profile_1_decodes_like_the_hardware_probe()
    {
        var p = Profile.Decode(LoadFixture("onboard-c08b.json")[0x0001]);
        Assert.Equal(1000, p.ReportRateHz);
        Assert.Equal(1, p.DefaultDpiIndex);
        Assert.Equal(new ushort[] { 1200, 2400, 3200, 6400, 0 }, p.Dpi);
        Assert.IsType<MouseButtonBinding>(p.Buttons[0]);
        Assert.Equal(SpecialFunction.DpiShift, Assert.IsType<SpecialBinding>(p.Buttons[5]).Function);
        Assert.Equal(SpecialFunction.ProfileCycle, Assert.IsType<SpecialBinding>(p.Buttons[8]).Function);
    }

    [Fact]
    public void Editing_one_field_keeps_every_other_byte()
    {
        var raw = LoadFixture("onboard-c08b.json")[0x0001];
        var p = Profile.Decode(raw);
        p.Dpi[0] = 800;
        p.Buttons[6] = new KeyBinding(HidKeys_Ctrl, 0x06); // Ctrl+C
        var o = p.Encode();
        Assert.True(Crc16.IsValid(o));
        Assert.Equal(800, o[3] | o[4] << 8);
        Assert.Equal(new byte[] { 0x80, 0x02, 0x01, 0x06 }, o[56..60]);
        for (int i = 0; i < 253; i++)
        {
            if (i is 3 or 4 || i is >= 56 and < 60) continue;
            Assert.True(raw[i] == o[i], $"byte {i} changed");
        }
    }

    private const byte HidKeys_Ctrl = 0x01;

    [Fact]
    public void Directory_round_trips_and_keeps_reserved_bytes()
    {
        var raw = LoadFixture("onboard-c08b.json")[0x0000];
        var dir = ProfileDirectory.Decode(raw)!;
        Assert.Equal(5, dir.Entries.Count);
        Assert.Equal(raw, dir.Encode(255));
        dir.Entries[4] = dir.Entries[4] with { Enabled = false };
        var o = dir.Encode(255);
        Assert.Equal(0, o[4 * 4 + 2]);
        Assert.True(Crc16.IsValid(o));
    }

    [Fact]
    public void Blank_directory_means_factory_profiles()
    {
        Assert.Null(ProfileDirectory.Decode(new byte[255]));
        Assert.Null(ProfileDirectory.Decode(Enumerable.Repeat((byte)0xFF, 255).ToArray()));
    }

    [Theory]
    [InlineData("80010001", typeof(MouseButtonBinding))]
    [InlineData("8002011C", typeof(KeyBinding))]
    [InlineData("800300E9", typeof(ConsumerBinding))]
    [InlineData("9007FFFF", typeof(SpecialBinding))]
    [InlineData("900B0000", typeof(SpecialBinding))]
    [InlineData("8000FFFF", typeof(DisabledBinding))]
    [InlineData("FFFFFFFF", typeof(UnassignedBinding))]
    [InlineData("00030010", typeof(MacroBinding))]
    public void Bindings_decode_to_their_kind_and_encode_back(string hex, Type kind)
    {
        var raw = Convert.FromHexString(hex);
        var b = Binding.Decode(raw);
        Assert.IsType(kind, b);
        Assert.Equal(raw, b.Encode());
    }

    [Fact]
    public void Led_blocks_keep_unknown_bytes_while_the_effect_stays()
    {
        var raw = Convert.FromHexString("0A112233" + "1F40" + "05" + "32" + "AABBCC");
        var e = LedEffect.Decode(raw);
        Assert.Equal(LedEffectType.Breathing, e.Effect);
        Assert.Equal(8000, e.PeriodMs);
        Assert.Equal(50, e.Brightness);
        Assert.Equal(raw, e.Encode());
        var fixedOne = LedEffect.Fixed(new Rgb(1, 2, 3)).Encode();
        Assert.Equal(new byte[] { 1, 1, 2, 3, 0, 0, 0, 0, 0, 0, 0 }, fixedOne);
    }

    [Fact]
    public void Macros_encode_and_decode()
    {
        MacroStep[] steps =
        [
            new(MacroOp.KeyDown, 0x01, 0x06), new(MacroOp.Delay, 50), new(MacroOp.KeyUp, 0x01, 0x06),
            new(MacroOp.Wheel, -3), new(MacroOp.Move, -10, 20),
        ];
        var bytes = MacroCodec.Encode(steps);
        var sector = new byte[255];
        bytes.CopyTo(sector, 0);
        var back = MacroCodec.Decode(_ => sector, 1, 0);
        Assert.Equal(steps.Append(new MacroStep(MacroOp.End)), back);
    }

    [Fact]
    public void Dpi_list_of_the_c08b_parses_to_range_and_step()
    {
        Assert.Equal((100, 25600, 50), G502.ParseDpiList(Convert.FromHexString("0064E03264000000")));
    }
}

public class MacroLayoutTests
{
    private static List<MacroStep> TypeText(int keys)
    {
        var steps = new List<MacroStep>();
        for (int i = 0; i < keys; i++)
        {
            byte usage = (byte)(0x04 + i % 26);
            steps.Add(new(MacroOp.KeyDown, 0, usage));
            steps.Add(new(MacroOp.Delay, 30));
            steps.Add(new(MacroOp.KeyUp, 0, usage));
        }
        return steps;
    }

    [Fact]
    public void A_short_macro_fits_one_sealed_sector_and_decodes_back()
    {
        var steps = TypeText(5);
        var layout = MacroLayout.Build(steps, [6, 7], 255);
        Assert.Single(layout);
        Assert.True(Crc16.IsValid(layout[0].Data));
        var sectors = layout.ToDictionary(l => (int)l.Sector, l => l.Data);
        Assert.Equal(steps.Append(new MacroStep(MacroOp.End)), MacroCodec.Decode(s => sectors[s], 6, 0));
    }

    [Fact]
    public void A_long_macro_jumps_across_sectors_and_decodes_back()
    {
        var steps = TypeText(60); // 60 × 9 bytes = 540 bytes: three sectors
        var layout = MacroLayout.Build(steps, [9, 11, 12, 14], 255);
        Assert.Equal(3, layout.Count);
        Assert.Equal(new ushort[] { 9, 11, 12 }, layout.Select(l => l.Sector));
        Assert.All(layout, l => Assert.True(Crc16.IsValid(l.Data)));
        var sectors = layout.ToDictionary(l => (int)l.Sector, l => l.Data);
        Assert.Equal(steps.Append(new MacroStep(MacroOp.End)), MacroCodec.Decode(s => sectors[s], 9, 0));
    }

    [Fact]
    public void A_macro_too_long_for_the_free_sectors_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => MacroLayout.Build(TypeText(60), [6], 255));
    }

    [Fact]
    public void Sectors_of_referenced_macros_count_as_used()
    {
        var layout = MacroLayout.Build(TypeText(60), [9, 11, 12], 255);
        var sectors = layout.ToDictionary(l => l.Sector, l => l.Data);
        var profile = Profile.Decode(Convert.FromHexString(
            System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "onboard-c08b.json")))!
                ["sectors"]!["0x0001"]!.GetValue<string>()));
        profile.Buttons[3] = new MacroBinding(9, 0);
        var used = MacroLayout.SectorsInUse([profile], s => sectors.TryGetValue(s, out var d) ? d : new byte[255]);
        Assert.Equal(new HashSet<ushort> { 9, 11, 12 }, used);
    }
}

public class KeyboardLayoutTests
{
    [Fact]
    public void Letters_map_to_their_keys_and_capitals_add_shift()
    {
        // 'a' sits on the same key in QWERTY, QWERTZ and most other layouts
        Assert.Equal(((byte)0, (byte)0x04), G502Hub.Core.Keys.HidKeys.KeyForChar('a'));
        var capital = G502Hub.Core.Keys.HidKeys.KeyForChar('A');
        Assert.NotNull(capital);
        Assert.Equal(0x04, capital.Value.Usage);
        Assert.Equal(G502Hub.Core.Keys.HidKeys.LShift, capital.Value.Modifiers);
        Assert.Equal(((byte)0, (byte)0x28), G502Hub.Core.Keys.HidKeys.KeyForChar('\n'));
    }
}
