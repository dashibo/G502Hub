using G502Hub.Core.Services;

namespace G502Hub.Core.Tests;

public class ReleasesTests
{
    [Theory]
    [InlineData("v0.4.0", "0.4.0")]
    [InlineData("V1.2", "1.2.0")]
    [InlineData("1.10.3-beta.1", "1.10.3")]
    [InlineData("release-1", null)]
    [InlineData("", null)]
    public void Tags_become_versions(string tag, string? expected) =>
        Assert.Equal(expected is null ? null : Version.Parse(expected), Releases.ParseTag(tag));

    [Fact]
    public void Newer_compares_three_parts()
    {
        Assert.True(Releases.IsNewer(new Version(0, 5, 0), new Version(0, 4, 0, 0)));
        Assert.False(Releases.IsNewer(new Version(0, 4, 0), new Version(0, 4, 0, 7)));
        Assert.True(Releases.IsNewer(new Version(0, 10, 0), new Version(0, 9, 9)));
    }

    private const string Latest = """
        {
          "tag_name": "v0.5.0", "html_url": "https://github.com/me/g502hub-win/releases/tag/v0.5.0",
          "draft": false, "prerelease": false, "body": "Neu: Medien-Regeln",
          "assets": [
            { "name": "G502Hub.exe", "size": 76008071, "browser_download_url": "https://github.com/me/g502hub-win/releases/download/v0.5.0/G502Hub.exe" },
            { "name": "G502Hub.exe.sha256", "size": 80, "browser_download_url": "https://github.com/me/g502hub-win/releases/download/v0.5.0/G502Hub.exe.sha256" }
          ]
        }
        """;

    [Fact]
    public void Latest_release_answer_is_read()
    {
        var r = Releases.Parse(Latest)!;
        Assert.Equal(new Version(0, 5, 0), r.Version);
        Assert.Equal("v0.5.0", r.Tag);
        Assert.EndsWith("/G502Hub.exe", r.ExeUrl);
        Assert.EndsWith("/G502Hub.exe.sha256", r.ShaUrl);
        Assert.Equal(76008071, r.ExeSize);
        Assert.Equal("Neu: Medien-Regeln", r.Notes);
    }

    [Fact]
    public void Drafts_prereleases_and_odd_tags_are_ignored()
    {
        Assert.Null(Releases.Parse(Latest.Replace("\"prerelease\": false", "\"prerelease\": true")));
        Assert.Null(Releases.Parse(Latest.Replace("\"draft\": false", "\"draft\": true")));
        Assert.Null(Releases.Parse(Latest.Replace("v0.5.0\", \"html_url", "nightly\", \"html_url")));
        Assert.Null(Releases.Parse("""{ "message": "Not Found" }"""));
    }

    [Fact]
    public void Checksum_files_are_read_in_both_common_forms()
    {
        var hash = new string('a', 32) + new string('F', 32);
        Assert.Equal(hash.ToLowerInvariant(), Releases.ParseChecksum($"{hash}  G502Hub.exe\n"));
        Assert.Equal(hash.ToLowerInvariant(), Releases.ParseChecksum($"{hash}\r\n"));
        Assert.Equal(hash.ToLowerInvariant(), Releases.ParseChecksum($"{hash} *G502Hub.exe"));
        Assert.Null(Releases.ParseChecksum("not a hash"));
    }
}
