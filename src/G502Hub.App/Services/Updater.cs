using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using G502Hub.Core.Services;

namespace G502Hub.App.Services;

/// <summary>
/// Looks for a newer release on GitHub and replaces this EXE with it. Only GitHub is asked,
/// with a fixed user agent and no data about the user; the download is checked against the
/// SHA-256 checksum the release workflow publishes next to it.
/// </summary>
public static class Updater
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    static Updater()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("G502Hub-Updater");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    /// <summary>"owner/name" from the build (Directory.Build.props), or null when none is set.</summary>
    public static string? Repo { get; } = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "UpdateRepo")?.Value is { Length: > 0 } r && r.Contains('/') ? r.Trim() : null;

    public static Version Current { get; } = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    /// <summary>The latest release, or null when GitHub has none (yet).</summary>
    public static async Task<ReleaseInfo?> LatestAsync()
    {
        if (Repo is null) throw new InvalidOperationException(L("Für diese Version ist kein GitHub-Repository eingetragen."));
        using var response = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return Releases.Parse(await response.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// Download the new EXE, check it and swap it in: the running EXE is renamed to *.old
    /// (Windows allows that), the new one takes its place. Returns the path to start.
    /// </summary>
    public static async Task<string> DownloadAndReplaceAsync(ReleaseInfo release, IProgress<int>? progress = null)
    {
        if (release.ExeUrl is null) throw new InvalidOperationException(L("Das Release {0} enthält keine {1}.", release.Tag, Releases.ExeName));
        if (release.ShaUrl is null) throw new InvalidOperationException(L("Das Release {0} enthält keine Prüfsumme ({1}) – zur Sicherheit wird nicht aktualisiert.", release.Tag, Releases.ShaName));
        var target = Environment.ProcessPath ?? throw new InvalidOperationException(L("Pfad der App unbekannt."));
        if (!Installer.IsSingleFile) throw new InvalidOperationException(L("Updates gehen nur mit der fertigen EXE, nicht mit einem Entwickler-Build."));

        var expected = Releases.ParseChecksum(await Http.GetStringAsync(release.ShaUrl))
                       ?? throw new InvalidDataException(L("Die Prüfsummen-Datei des Releases ist unlesbar."));
        var temp = Path.Combine(Path.GetDirectoryName(target)!, $"G502Hub.{release.Version}.download");
        try
        {
            using (var response = await Http.GetAsync(release.ExeUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                long total = response.Content.Headers.ContentLength ?? release.ExeSize;
                await using var input = await response.Content.ReadAsStreamAsync();
                await using var output = File.Create(temp);
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await input.ReadAsync(buffer)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read));
                    done += read;
                    if (total > 0) progress?.Report((int)(done * 100 / total));
                }
            }

            string actual;
            await using (var file = File.OpenRead(temp))
                actual = Convert.ToHexString(await SHA256.HashDataAsync(file)).ToLowerInvariant();
            if (actual != expected) throw new InvalidDataException(L("Der Download stimmt nicht mit der Prüfsumme überein – das Update wurde verworfen."));

            var old = target + ".old";
            if (File.Exists(old)) File.Delete(old);
            File.Move(target, old);
            try { File.Move(temp, target); }
            catch { File.Move(old, target); throw; } // put the running version back
            return target;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>Remove the previous version left behind by an update.</summary>
    public static void CleanUpOld()
    {
        try
        {
            var old = Environment.ProcessPath + ".old";
            if (File.Exists(old)) File.Delete(old);
        }
        catch (Exception) { /* still in use; next start */ }
    }
}
