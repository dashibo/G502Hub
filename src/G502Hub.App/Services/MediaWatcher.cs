using System.IO;
using G502Hub.Core.Rules;
using Windows.Media.Control;

namespace G502Hub.App.Services;

/// <summary>A media session and how to load its cover picture.</summary>
public sealed record MediaSession(MediaState State, Func<Task<Stream?>> OpenCover)
{
    /// <summary>Changes with the track: cover colours are only worked out again then.</summary>
    public string Key => $"{State.App}|{State.Title}|{State.Artist}";
}

/// <summary>
/// What music or video plays right now, from the media sessions Windows shows in its volume
/// flyout (Spotify, browsers, VLC, the Media Player …).
/// </summary>
public sealed class MediaWatcher
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private bool _unavailable;

    public async Task<List<MediaSession>> SessionsAsync()
    {
        var list = new List<MediaSession>();
        if (_unavailable) return list;
        try
        {
            _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            foreach (var s in _manager.GetSessions())
            {
                var info = s.GetPlaybackInfo();
                bool playing = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                GlobalSystemMediaTransportControlsSessionMediaProperties? props = null;
                try { props = await s.TryGetMediaPropertiesAsync(); }
                catch (Exception) { /* some players answer slowly or not at all */ }
                var state = new MediaState(AppName(s.SourceAppUserModelId), props?.Title ?? "", props?.Artist ?? "", playing);
                var thumb = props?.Thumbnail;
                list.Add(new MediaSession(state, async () =>
                {
                    if (thumb is null) return null;
                    var stream = await thumb.OpenReadAsync();
                    return stream.AsStreamForRead();
                }));
            }
        }
        catch (Exception)
        {
            _unavailable = true; // e.g. Windows N without media features
        }
        return list;
    }

    /// <summary>Browsers and players that report a cryptic id instead of a name.</summary>
    private static readonly Dictionary<string, string> KnownApps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["308046B0AF4A39CB"] = "Firefox", ["6F193CCC56814779"] = "Firefox", ["Chrome"] = "Chrome",
        ["MSEdge"] = "Edge", ["Opera"] = "Opera", ["Brave"] = "Brave",
        ["Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic"] = "Media Player",
        ["SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"] = "Spotify",
    };

    /// <summary>"Spotify.exe" → "Spotify", "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic" → "Microsoft.ZuneMusic".</summary>
    private static string AppName(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        if (KnownApps.TryGetValue(id, out var known)) return known;
        var name = id.Contains('!') ? id[(id.IndexOf('!') + 1)..] : id;
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(name) : name;
    }
}
