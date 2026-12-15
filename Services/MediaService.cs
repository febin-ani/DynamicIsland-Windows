using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using GsmtcManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using GsmtcSession = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using PlaybackStatus = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace DynamicIsland.Services;

internal sealed record MediaSnapshot(
    string Title,
    string Artist,
    string AppName,
    bool IsPlaying,
    bool IsVideo,
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset PositionSampledAt,
    bool CanSeek,
    bool CanNext,
    bool CanPrevious,
    ImageSource? Artwork,
    Color Accent,
    bool AudioOnly = false,   // found through the audio mixer: no controls, only "show the window"
    IntPtr Window = default)
{
    public TimeSpan LivePosition
    {
        get
        {
            if (!IsPlaying || Duration <= TimeSpan.Zero) return Position;
            var p = Position + (DateTimeOffset.Now - PositionSampledAt);
            return p > Duration ? Duration : p;
        }
    }

    /// <summary>Width / height of the artwork; 16:9 for most video thumbnails.</summary>
    public double ArtAspect => Artwork is BitmapSource b && b.PixelHeight > 0 ? (double)b.PixelWidth / b.PixelHeight : 1;
}

/// <summary>
/// Follows everything Windows knows is playing: music apps, YouTube and other sites in any browser,
/// video players, podcasts, through GlobalSystemMediaTransportControls. All sessions are watched and the
/// one that is actually playing wins, so a paused app doesn't hide a playing video.
/// Raises <see cref="Changed"/> on a background thread.
/// </summary>
internal sealed class MediaService : IDisposable
{
    private static readonly Color DefaultAccent = Color.FromRgb(0xF2, 0xF2, 0xF7);

    private readonly object _gate = new();
    private readonly List<GsmtcSession> _watched = new();
    private GsmtcManager? _manager;
    private GsmtcSession? _session;
    private string? _artKey;
    // One shared load per track: every refresh awaits the same task, so a burst of events
    // can't publish a snapshot without the artwork that is still loading.
    private Task<(ImageSource? Art, Color Accent)> _artTask = Task.FromResult<(ImageSource?, Color)>((null, DefaultAccent));
    private int _refreshVersion;

    public MediaSnapshot? Current { get; private set; }
    public event Action<MediaSnapshot?>? Changed;

    public async Task StartAsync()
    {
        try
        {
            _manager = await GsmtcManager.RequestAsync();
            _manager.SessionsChanged += (_, _) => SyncSessions();
            _manager.CurrentSessionChanged += (_, _) => SelectAndRefresh();
            SyncSessions();
        }
        catch (Exception ex)
        {
            Log.Error("Media service failed to start", ex);
        }
    }

    /// <summary>Subscribe to every session Windows reports, and drop the ones that went away.</summary>
    private void SyncSessions()
    {
        var current = _manager?.GetSessions().ToList() ?? new List<GsmtcSession>();
        lock (_gate)
        {
            foreach (var gone in _watched.Where(w => !current.Any(c => SameSession(c, w))).ToList())
            {
                Unsubscribe(gone);
                _watched.Remove(gone);
            }
            foreach (var added in current.Where(c => !_watched.Any(w => SameSession(c, w))))
            {
                added.MediaPropertiesChanged += OnSessionChanged;
                added.PlaybackInfoChanged += OnSessionChanged;
                added.TimelinePropertiesChanged += OnSessionChanged;
                _watched.Add(added);
            }
        }
        SelectAndRefresh();
    }

    private static bool SameSession(GsmtcSession a, GsmtcSession b) =>
        ReferenceEquals(a, b) || a.Equals(b);

    private void Unsubscribe(GsmtcSession s)
    {
        try
        {
            s.MediaPropertiesChanged -= OnSessionChanged;
            s.PlaybackInfoChanged -= OnSessionChanged;
            s.TimelinePropertiesChanged -= OnSessionChanged;
        }
        catch { /* the app already closed */ }
    }

    private void OnSessionChanged(GsmtcSession sender, object args) => SelectAndRefresh();

    /// <summary>
    /// Playing beats paused. Among playing sessions keep the one already shown (no flicker), then
    /// Windows' "current" one, then any. With nothing playing, keep showing the last one.
    /// </summary>
    private void SelectAndRefresh()
    {
        lock (_gate)
        {
            var system = _manager?.GetCurrentSession();
            var sessions = _watched.ToList();

            bool IsPlaying(GsmtcSession? s)
            {
                try { return s?.GetPlaybackInfo()?.PlaybackStatus == PlaybackStatus.Playing; }
                catch { return false; }
            }
            bool Alive(GsmtcSession? s) => s != null && sessions.Any(w => SameSession(w, s));

            GsmtcSession? pick =
                (Alive(_session) && IsPlaying(_session)) ? _session :
                (Alive(system) && IsPlaying(system)) ? system :
                sessions.FirstOrDefault(IsPlaying) ??
                (Alive(_session) ? _session : null) ??
                (Alive(system) ? system : null) ??
                sessions.FirstOrDefault();

            _session = pick;
        }
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        int version = System.Threading.Interlocked.Increment(ref _refreshVersion);
        var session = _session;
        try
        {
            if (session == null)
            {
                Publish(null);
                return;
            }

            var props = await session.TryGetMediaPropertiesAsync();
            if (version != System.Threading.Volatile.Read(ref _refreshVersion)) return; // a newer refresh superseded this one

            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();

            if (props == null || string.IsNullOrWhiteSpace(props.Title))
            {
                Publish(null);
                return;
            }

            // Browsers often send the title first and the artwork a moment later, so whether a
            // thumbnail exists is part of the key: its arrival triggers a reload.
            string key = $"{session.SourceAppUserModelId}|{props.Title}|{props.Artist}|{props.AlbumTitle}|{props.Thumbnail != null}";
            Task<(ImageSource? Art, Color Accent)> artTask;
            lock (_gate)
            {
                if (key != _artKey)
                {
                    _artKey = key;
                    _artTask = LoadArtworkAsync(props.Thumbnail);
                }
                artTask = _artTask;
            }
            var (art, accent) = await artTask;
            if (version != System.Threading.Volatile.Read(ref _refreshVersion)) return;

            string app = FriendlyAppName(session.SourceAppUserModelId);
            // Videos usually have no artist; browsers put the channel in Artist when they know it.
            string artist = !string.IsNullOrWhiteSpace(props.Artist) ? props.Artist
                          : !string.IsNullOrWhiteSpace(props.AlbumArtist) ? props.AlbumArtist
                          : !string.IsNullOrWhiteSpace(props.Subtitle) ? props.Subtitle
                          : "";
            bool isVideo = props.PlaybackType == Windows.Media.MediaPlaybackType.Video
                        || playback?.PlaybackType == Windows.Media.MediaPlaybackType.Video;
            var controls = playback?.Controls;
            var duration = timeline.EndTime - timeline.StartTime;

            Publish(new MediaSnapshot(
                props.Title.Trim(),
                artist.Trim(),
                app,
                playback?.PlaybackStatus == PlaybackStatus.Playing,
                isVideo,
                timeline.Position - timeline.StartTime,
                duration,
                timeline.LastUpdatedTime,
                duration > TimeSpan.Zero && controls?.IsPlaybackPositionEnabled == true,
                controls?.IsNextEnabled ?? true,
                controls?.IsPreviousEnabled ?? true,
                art,
                accent));
        }
        catch (Exception ex)
        {
            // Sessions vanish mid-call when an app or tab closes; pick again from what's left.
            Log.Warn($"Media refresh failed: {ex.GetType().Name} {ex.Message} (0x{ex.HResult:X8})");
            if (version == System.Threading.Volatile.Read(ref _refreshVersion)) Publish(null);
        }
    }

    private void Publish(MediaSnapshot? snapshot)
    {
        Current = snapshot;
        Changed?.Invoke(snapshot);
    }

    private static async Task<(ImageSource?, Color)> LoadArtworkAsync(Windows.Storage.Streams.IRandomAccessStreamReference? thumb)
    {
        if (thumb == null) return (null, DefaultAccent);
        try
        {
            using var winStream = await thumb.OpenReadAsync();
            using var stream = winStream.AsStreamForRead();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            buffer.Position = 0;

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 160;
            image.StreamSource = buffer;
            image.EndInit();
            image.Freeze();
            return (image, AverageColor(image));
        }
        catch (Exception ex)
        {
            Log.Warn("Artwork load failed: " + ex.Message);
            return (null, DefaultAccent);
        }
    }

    /// <summary>Average of a downscaled copy, brightened so it reads on black.</summary>
    internal static Color AccentOf(BitmapSource source) => AverageColor(source);

    private static Color AverageColor(BitmapSource source)
    {
        var small = new TransformedBitmap(source, new ScaleTransform(8.0 / source.PixelWidth, 8.0 / source.PixelHeight));
        var bgra = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight;
        var px = new byte[w * h * 4];
        bgra.CopyPixels(px, w * 4, 0);

        double r = 0, g = 0, b = 0;
        int n = w * h;
        for (int i = 0; i < px.Length; i += 4) { b += px[i]; g += px[i + 1]; r += px[i + 2]; }
        r /= n; g /= n; b /= n;

        double max = Math.Max(r, Math.Max(g, b));
        if (max < 1) return DefaultAccent;
        double scale = Math.Max(1.0, 200.0 / max); // lift dark covers so the accent stays visible
        return Color.FromRgb((byte)Math.Min(255, r * scale), (byte)Math.Min(255, g * scale), (byte)Math.Min(255, b * scale));
    }

    /// <summary>
    /// Turns the id Windows reports into a name. Examples: "Spotify.exe", "Brave.5YOGNLLNYWVJFMTNKFIGV6HPY4"
    /// (Chromium browsers add an install hash), "308046B0AF4A39CB" (Firefox is only a hash),
    /// "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic" (Store apps).
    /// </summary>
    internal static string FriendlyAppName(string aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid)) return "";
        string s = aumid.Trim();
        int bang = s.LastIndexOf('!');
        if (bang >= 0) s = s[(bang + 1)..];
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        int underscore = s.IndexOf('_');
        if (underscore > 0) s = s[..underscore]; // Store package family suffix

        // Last meaningful dot-separated part, skipping install hashes.
        var parts = s.Split('.', StringSplitOptions.RemoveEmptyEntries);
        string name = parts.Reverse().FirstOrDefault(p => !LooksLikeHash(p)) ?? "";

        string known = (name.Length > 0 ? name : s).ToLowerInvariant() switch
        {
            "zunemusic" => "Media Player",
            "zunevideo" => "Movies & TV",
            "msedge" or "microsoftedge" => "Edge",
            "chrome" or "googlechrome" => "Chrome",
            "firefox" or "308046b0af4a39cb" => "Firefox",
            "brave" => "Brave",
            "opera" or "operastable" => "Opera",
            "vivaldi" => "Vivaldi",
            "vlc" => "VLC",
            "spotify" => "Spotify",
            _ => "",
        };
        if (known.Length > 0) return known;
        if (name.Length == 0) return "Browser"; // only a hash, e.g. an unknown browser build
        return char.ToUpperInvariant(name[0]) + name[1..];
    }

    private static bool LooksLikeHash(string part) =>
        part.Length >= 12 && part.All(char.IsLetterOrDigit) && part.Any(char.IsDigit) &&
        part.Count(char.IsUpper) + part.Count(char.IsDigit) == part.Length;

    public Task TogglePlayPause() => Try(s => s.TryTogglePlayPauseAsync().AsTask());
    public Task Next() => Try(s => s.TrySkipNextAsync().AsTask());
    public Task Previous() => Try(s => s.TrySkipPreviousAsync().AsTask());
    public Task Seek(TimeSpan position) => Try(s => s.TryChangePlaybackPositionAsync(position.Ticks).AsTask());

    private async Task Try(Func<GsmtcSession, Task<bool>> action)
    {
        var s = _session;
        if (s == null) return;
        try { await action(s); }
        catch (Exception ex) { Log.Warn("Media command failed: " + ex.Message); }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (var w in _watched) Unsubscribe(w);
            _watched.Clear();
            _session = null;
        }
        _manager = null;
    }
}
