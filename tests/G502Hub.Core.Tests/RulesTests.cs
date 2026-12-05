using G502Hub.Core.Rules;

namespace G502Hub.Core.Tests;

public class RulesTests
{
    private static AppRule Rule(string kind, string pattern, int profile = 0, string lighting = AppRule.KeepLighting, bool onlyFront = true) =>
        new() { Kind = kind, Pattern = pattern, Name = pattern, Profile = profile, Lighting = lighting, OnlyForeground = onlyFront };

    [Theory]
    [InlineData("cs2.exe", @"D:\Steam\steamapps\common\cs2\game\bin\win64\cs2.exe", true)]
    [InlineData("CS2", @"D:\Steam\steamapps\common\cs2\game\bin\win64\cs2.exe", true)]
    [InlineData("cs2.exe", @"C:\Tools\cs2.exe.bak", false)]
    [InlineData("cs2.exe", @"C:\Tools\notcs2.exe", false)]
    public void Program_rules_match_the_file_name(string pattern, string path, bool expected) =>
        Assert.Equal(expected, RuleEngine.Matches(Rule(AppRule.Program, pattern), path, null));

    [Fact]
    public void Folder_rules_match_every_program_inside_but_not_a_sibling_folder()
    {
        var r = Rule(AppRule.Folder, @"C:\Steam\steamapps\common\Oboro no Ichi\");
        Assert.True(RuleEngine.Matches(r, @"C:\Steam\steamapps\common\Oboro no Ichi\bin\game.exe", null));
        Assert.True(RuleEngine.Matches(r, @"c:\steam\steamapps\common\oboro no ichi\game.exe", null));
        Assert.False(RuleEngine.Matches(r, @"C:\Steam\steamapps\common\Oboro no Ichi 2\game.exe", null));
    }

    [Fact]
    public void Title_rules_look_at_the_window_title_only()
    {
        var r = Rule(AppRule.Title, "YouTube");
        Assert.True(RuleEngine.Matches(r, @"C:\x\firefox.exe", "Musik - youtube — Mozilla Firefox"));
        Assert.False(RuleEngine.Matches(r, @"C:\YouTube\app.exe", null));
        Assert.False(RuleEngine.Matches(Rule(AppRule.Title, "  "), @"C:\x\a.exe", "anything"));
    }

    [Fact]
    public void First_enabled_rule_wins_and_background_rules_use_running_programs()
    {
        var game = Rule(AppRule.Program, "game.exe", profile: 2, onlyFront: false);
        var browser = Rule(AppRule.Program, "firefox.exe", profile: 3);
        var off = Rule(AppRule.Program, "firefox.exe", profile: 4);
        off.Enabled = false;
        var rules = new[] { off, game, browser };
        var fg = new ForegroundApp(@"C:\x\firefox.exe", "Start");
        Assert.Same(game, RuleEngine.Find(rules, fg, [@"C:\games\game.exe"]));
        Assert.Same(browser, RuleEngine.Find(rules, fg, [@"C:\x\other.exe"]));
        Assert.Null(RuleEngine.Find(rules, new ForegroundApp(@"C:\x\code.exe", ""), []));
        game.OnlyForeground = true;
        Assert.Same(browser, RuleEngine.Find(rules, fg, [@"C:\games\game.exe"]));
    }

    [Fact]
    public void Switcher_switches_on_rule_changes_and_brings_the_old_profile_back()
    {
        var s = new RuleSwitcher();
        var game = Rule(AppRule.Program, "game.exe", profile: 2, lighting: "audio");
        var video = Rule(AppRule.Title, "YouTube", lighting: "screen"); // keeps the profile

        Assert.Equal(new RuleDecision(null, null, null), s.Update(null, 1)); // start-up: nothing to undo
        Assert.Null(s.Update(null, 1));

        Assert.Equal(new RuleDecision(game, 2, "audio"), s.Update(game, 1));
        Assert.Null(s.Update(game, 2));
        Assert.Null(s.Update(game, 4)); // the user picked profile 4 by hand: left alone

        // to a rule without a profile: the profile from before the first rule comes back
        Assert.Equal(new RuleDecision(video, 1, "screen"), s.Update(video, 4));
        Assert.Equal(new RuleDecision(null, 1, null), s.Update(null, 1));
        Assert.Null(s.Update(null, 1));
    }

    [Fact]
    public void Switcher_uses_the_fixed_default_profile_and_sees_edited_rules()
    {
        var s = new RuleSwitcher { DefaultProfile = 5 };
        var game = Rule(AppRule.Program, "game.exe", profile: 2);
        s.Update(null, 1);
        Assert.Equal(2, s.Update(game, 1)!.Profile);
        game.Profile = 3; // edited while it holds
        Assert.Equal(3, s.Update(game, 2)!.Profile);
        Assert.Equal(5, s.Update(null, 3)!.Profile);
    }

    [Fact]
    public void Switcher_end_restores_and_resets()
    {
        var s = new RuleSwitcher();
        s.Update(null, 2);
        s.Update(Rule(AppRule.Program, "game.exe", profile: 4), 2);
        Assert.Equal(new RuleDecision(null, 2, null), s.End());
        Assert.Equal(new RuleDecision(null, null, null), s.End());
    }

    [Fact]
    public void Steam_library_and_manifest_files_are_read()
    {
        const string vdf = "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"C:\\\\Steam\"\n\t\t\"label\"\t\t\"\"\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"D:\\\\SteamLibrary\"\n\t}\n}";
        Assert.Equal([@"C:\Steam", @"D:\SteamLibrary"], GameScanner.ParseSteamLibraries(vdf));

        const string acf = "\"AppState\"\n{\n\t\"appid\"\t\t\"4559930\"\n\t\"Universe\"\t\t\"1\"\n\t\"name\"\t\t\"Oboro no Ichi\"\n\t\"installdir\"\t\t\"Oboro no Ichi\"\n}";
        Assert.Equal(("4559930", "Oboro no Ichi", "Oboro no Ichi"), GameScanner.ParseSteamManifest(acf));
        Assert.Null(GameScanner.ParseSteamManifest("\"AppState\" { \"appid\" \"1\" }"));
    }

    [Fact]
    public void Epic_manifests_keep_games_only()
    {
        const string game = """{ "DisplayName": "Fortnite", "InstallLocation": "C:/Program Files/Epic Games/Fortnite", "AppCategories": ["public", "games", "applications"] }""";
        const string plugin = """{ "DisplayName": "Some Plugin", "InstallLocation": "C:/x", "AppCategories": ["plugins"] }""";
        Assert.Equal(new InstalledGame("Fortnite", @"C:\Program Files\Epic Games\Fortnite", "Epic"), GameScanner.ParseEpicManifest(game));
        Assert.Null(GameScanner.ParseEpicManifest(plugin));
    }
}

public class MediaAndCoverTests
{
    [Fact]
    public void Media_rules_hold_while_matching_media_plays()
    {
        var any = new AppRule { Kind = AppRule.Media, Pattern = "", Name = "Musik" };
        var yt = new AppRule { Kind = AppRule.Media, Pattern = "youtube", Name = "YouTube" };
        var spotify = new MediaState("Spotify.exe", "Song", "Band", Playing: true);
        var paused = new MediaState("Chrome", "Clip - YouTube", "", Playing: false);
        var video = new MediaState("Chrome", "Clip - YouTube", "", Playing: true);

        Assert.Null(RuleEngine.Find([yt, any], null, null, [paused]));
        Assert.Same(any, RuleEngine.Find([yt, any], null, null, [paused, spotify], out var playing));
        Assert.Same(spotify, playing);
        Assert.Same(yt, RuleEngine.Find([yt, any], null, null, [spotify, video], out playing));
        Assert.Same(video, playing);
        Assert.Same(any, RuleEngine.Find([new AppRule { Kind = AppRule.Media, Pattern = "spotify" }, any], null, null, [video]));
        Assert.False(RuleEngine.Matches(yt, @"C:\youtube.exe", "YouTube")); // never by window
    }

    private static byte[] Image(params (int Count, byte R, byte G, byte B)[] parts)
    {
        var list = new List<byte>();
        foreach (var (n, r, g, b) in parts)
            for (int i = 0; i < n; i++) list.AddRange([b, g, r, 255]);
        return list.ToArray();
    }

    [Fact]
    public void Cover_colours_take_the_strongest_colour_and_a_different_second_one()
    {
        // mostly dark grey background, a big red area, a smaller blue one
        var (dpi, logo) = CoverColors.FromPixels(Image((500, 40, 40, 40), (300, 200, 30, 20), (120, 20, 60, 190)));
        Assert.True(dpi.R == 255 && dpi.G < 60 && dpi.B < 60, $"red expected, got {dpi}");
        Assert.True(logo.B == 255 && logo.R < 80, $"blue expected, got {logo}");
    }

    [Fact]
    public void Cover_colours_of_a_grey_image_are_white_and_one_colour_is_used_twice()
    {
        var (dpi, logo) = CoverColors.FromPixels(Image((400, 30, 30, 30), (400, 220, 220, 220)));
        Assert.Equal(new G502Hub.Core.Onboard.Rgb(255, 255, 255), dpi);
        Assert.Equal(dpi, logo);
        var (g1, g2) = CoverColors.FromPixels(Image((400, 30, 30, 30), (200, 30, 180, 40)));
        Assert.Equal(g1, g2);
        Assert.True(g1.G == 255 && g1.R < 80);
    }

    [Fact]
    public void Steam_artwork_is_found_in_old_and_new_cache_layouts()
    {
        var dir = Directory.CreateTempSubdirectory("g502art").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "10_header.jpg"), "x");
            Directory.CreateDirectory(Path.Combine(dir, "20", "abc"));
            File.WriteAllText(Path.Combine(dir, "20", "abc", "library_hero.jpg"), "x");
            Directory.CreateDirectory(Path.Combine(dir, "20", "def"));
            File.WriteAllText(Path.Combine(dir, "20", "def", "library_capsule.jpg"), "x");
            Assert.Equal(Path.Combine(dir, "10_header.jpg"), SteamArtwork.Find(dir, "10"));
            Assert.Equal(Path.Combine(dir, "20", "def", "library_capsule.jpg"), SteamArtwork.Find(dir, "20"));
            Assert.Null(SteamArtwork.Find(dir, "30"));
            Assert.Null(SteamArtwork.Find(dir, @"..\20"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
