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
    IntPtr Window = default,
    string Album = "")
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
    private System.Threading.Timer? _health;
    private int _reconnecting;

    public MediaSnapshot? Current { get; private set; }
    public event Action<MediaSnapshot?>? Changed;

    public async Task StartAsync()
    {
        try
        {
            await ConnectAsync();
        }
        catch (Exception ex)
        {
            Log.Error("Media service failed to start", ex);
        }
        // Events alone aren't enough: a session that died mid-call, or a manager whose connection to
        // Windows broke, would leave the island blank until something else happened. Check every few seconds.
        _health = new System.Threading.Timer(_ => HealthCheck(), null, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
    }

    private async Task ConnectAsync()
    {
        var old = _manager;
        if (old != null)
        {
            try { old.SessionsChanged -= OnSessionsChanged; old.CurrentSessionChanged -= OnCurrentChanged; } catch { }
        }
        var manager = await GsmtcManager.RequestAsync();
        manager.SessionsChanged += OnSessionsChanged;
        manager.CurrentSessionChanged += OnCurrentChanged;
        lock (_gate)
        {
            foreach (var w in _watched) Unsubscribe(w);
            _watched.Clear();
            _session = null;
            _manager = manager;
        }
        SyncSessions();
    }

    private void OnSessionsChanged(GsmtcManager sender, SessionsChangedEventArgs args) => SyncSessions();
    private void OnCurrentChanged(GsmtcManager sender, CurrentSessionChangedEventArgs args) => SelectAndRefresh();

    private void HealthCheck()
    {
        try
        {
            if (_manager == null) { _ = ReconnectAsync(); return; }
            _manager.GetSessions(); // throws if the connection to the media service broke
            if (Current is not { IsPlaying: true }) SyncSessions(); // nothing (playing) shown: look again
        }
        catch (Exception ex)
        {
            Log.Warn($"Media sessions unreachable, reconnecting (0x{ex.HResult:X8})");
            _ = ReconnectAsync();
        }
    }

    private async Task ReconnectAsync()
    {
        if (System.Threading.Interlocked.Exchange(ref _reconnecting, 1) == 1) return;
        try { await ConnectAsync(); }
        catch (Exception ex) { Log.Warn("Media reconnect failed: " + ex.Message); }
        finally { System.Threading.Interlocked.Exchange(ref _reconnecting, 0); }
    }

    /// <summary>Subscribe to every session Windows reports, and drop the ones that went away.</summary>
    private void SyncSessions()
    {
        List<GsmtcSession> current;
        try { current = _manager?.GetSessions().ToList() ?? new List<GsmtcSession>(); }
        catch { return; } // HealthCheck reconnects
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

            // Browsers often send the new title first and the new artwork a moment later, so the key is
            // the image itself: a changed picture is reloaded even when the title stayed the same.
            byte[]? thumbBytes = await ReadThumbnailAsync(props.Thumbnail);
            if (version != System.Threading.Volatile.Read(ref _refreshVersion)) return;
            string key = $"{session.SourceAppUserModelId}|{Hash(thumbBytes)}";
            Task<(ImageSource? Art, Color Accent)> artTask;
            lock (_gate)
            {
                if (key != _artKey)
                {
                    _artKey = key;
                    _artTask = Task.FromResult(DecodeArtwork(thumbBytes));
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
                accent,
                Album: (props.AlbumTitle ?? "").Trim()));
        }
        catch (Exception ex)
        {
            // Sessions vanish mid-call when an app or tab closes; pick again from what's left.
            Log.Warn($"Media refresh failed: {ex.GetType().Name} {ex.Message} (0x{ex.HResult:X8})");
            if (version != System.Threading.Volatile.Read(ref _refreshVersion)) return;
            bool dropped;
            lock (_gate)
            {
                dropped = session != null && _watched.Remove(session);
                if (dropped) Unsubscribe(session!);
                if (ReferenceEquals(_session, session)) _session = null;
            }
            if (dropped) SelectAndRefresh(); // try the sessions that are left
            else Publish(null);
        }
    }

    private void Publish(MediaSnapshot? snapshot)
    {
        if (snapshot == null && Current == null) return; // nothing new to say
        Current = snapshot;
        Changed?.Invoke(snapshot);
    }

    private static async Task<byte[]?> ReadThumbnailAsync(Windows.Storage.Streams.IRandomAccessStreamReference? thumb)
    {
        if (thumb == null) return null;
        try
        {
            using var winStream = await thumb.OpenReadAsync();
            using var stream = winStream.AsStreamForRead();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            return buffer.Length > 0 ? buffer.ToArray() : null;
        }
        catch (Exception ex)
        {
            Log.Warn("Artwork read failed: " + ex.Message);
            return null;
        }
    }

    private static string Hash(byte[]? data) =>
        data == null ? "none" : Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(data));

    private static (ImageSource?, Color) DecodeArtwork(byte[]? data)
    {
        if (data == null) return (null, DefaultAccent);
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 320; // sharp enough for the banner
            image.StreamSource = new MemoryStream(data);
            image.EndInit();
            image.Freeze();
            return (image, AverageColor(image));
        }
        catch (Exception ex)
        {
            Log.Warn("Artwork decode failed: " + ex.Message);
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
        _health?.Dispose();
        lock (_gate)
        {
            foreach (var w in _watched) Unsubscribe(w);
            _watched.Clear();
            _session = null;
        }
        _manager = null;
    }
}
