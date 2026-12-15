using System;
using System.IO;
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
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset PositionSampledAt,
    ImageSource? Artwork,
    Color Accent)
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
}

/// <summary>
/// Follows the system "now playing" session (Spotify, browsers, Media Player, ...) through
/// GlobalSystemMediaTransportControls. Raises <see cref="Changed"/> on a background thread.
/// </summary>
internal sealed class MediaService : IDisposable
{
    private static readonly Color DefaultAccent = Color.FromRgb(0xF2, 0xF2, 0xF7);

    private GsmtcManager? _manager;
    private GsmtcSession? _session;
    private string? _artKey;
    private ImageSource? _art;
    private Color _accent = DefaultAccent;
    private int _refreshVersion;

    public MediaSnapshot? Current { get; private set; }
    public event Action<MediaSnapshot?>? Changed;

    public async Task StartAsync()
    {
        try
        {
            _manager = await GsmtcManager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => AttachSession();
            AttachSession();
        }
        catch (Exception ex)
        {
            Log.Error("Media service failed to start", ex);
        }
    }

    private void AttachSession()
    {
        if (_session != null)
        {
            _session.MediaPropertiesChanged -= OnSessionChanged;
            _session.PlaybackInfoChanged -= OnSessionChanged;
            _session.TimelinePropertiesChanged -= OnSessionChanged;
        }

        _session = _manager?.GetCurrentSession();

        if (_session != null)
        {
            _session.MediaPropertiesChanged += OnSessionChanged;
            _session.PlaybackInfoChanged += OnSessionChanged;
            _session.TimelinePropertiesChanged += OnSessionChanged;
        }
        _ = RefreshAsync();
    }

    private void OnSessionChanged(GsmtcSession sender, object args) => _ = RefreshAsync();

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

            string key = $"{session.SourceAppUserModelId}|{props.Title}|{props.Artist}|{props.AlbumTitle}";
            if (key != _artKey)
            {
                _artKey = key;
                (_art, _accent) = await LoadArtworkAsync(props.Thumbnail);
                if (version != System.Threading.Volatile.Read(ref _refreshVersion)) return;
            }

            Publish(new MediaSnapshot(
                props.Title.Trim(),
                string.IsNullOrWhiteSpace(props.Artist) ? props.AlbumArtist ?? "" : props.Artist,
                FriendlyAppName(session.SourceAppUserModelId),
                playback?.PlaybackStatus == PlaybackStatus.Playing,
                timeline.Position,
                timeline.EndTime - timeline.StartTime,
                timeline.LastUpdatedTime,
                _art,
                _accent));
        }
        catch (Exception ex)
        {
            // Sessions vanish mid-call when an app closes; treat it as "nothing playing".
            Log.Warn("Media refresh failed: " + ex.Message);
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

    private static string FriendlyAppName(string aumid)
    {
        if (string.IsNullOrEmpty(aumid)) return "";
        string s = aumid;
        int bang = s.LastIndexOf('!');
        if (bang >= 0) s = s[(bang + 1)..];
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        int dot = s.LastIndexOf('.');
        if (dot >= 0 && dot < s.Length - 1) s = s[(dot + 1)..];
        return s switch
        {
            "ZuneMusic" => "Media Player",
            "msedge" => "Edge",
            "chrome" => "Chrome",
            "firefox" => "Firefox",
            _ => char.ToUpperInvariant(s[0]) + s[1..],
        };
    }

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
        if (_session != null)
        {
            _session.MediaPropertiesChanged -= OnSessionChanged;
            _session.PlaybackInfoChanged -= OnSessionChanged;
            _session.TimelinePropertiesChanged -= OnSessionChanged;
        }
        _session = null;
        _manager = null;
    }
}
