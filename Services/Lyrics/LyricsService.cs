using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace DynamicIsland.Services.Lyrics;

internal enum LyricsState { Loading, Synced, Plain, NotFound, Unavailable }

/// <param name="Key">The song this answers (<see cref="LyricsService.KeyOf"/>); callers drop results for an older song.</param>
internal sealed record LyricsResult(string Key, LyricsState State, IReadOnlyList<LyricLine> Lines, string Plain)
{
    public static LyricsResult Of(string key, LyricsState state) => new(key, state, Array.Empty<LyricLine>(), "");
}

/// <summary>
/// Looks up lyrics for the playing song on lrclib.net. Only used when the user turns lyrics on:
/// nothing here touches the network until <see cref="GetAsync"/> is called. Sends the song's title,
/// artist, album and length, nothing about the user. Answers are kept in memory for the app's lifetime.
/// </summary>
internal sealed class LyricsService : IDisposable
{
    private const string Site = "https://lrclib.net/";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    private readonly object _gate = new();
    private readonly Dictionary<string, LyricsResult> _cache = new();
    private HttpClient? _http;
    private string? _lastKey;

    public static string KeyOf(MediaSnapshot s) =>
        string.Join("|", s.Title, s.Artist, s.Album,
            Math.Round(s.Duration.TotalSeconds).ToString(CultureInfo.InvariantCulture)).ToLowerInvariant();

    public async Task<LyricsResult> GetAsync(MediaSnapshot s)
    {
        string key = KeyOf(s);
        HttpClient http;
        lock (_gate)
        {
            // A failed lookup is retried only once the user has moved on to another song and back.
            if (_lastKey != null && _lastKey != key && _cache.TryGetValue(_lastKey, out var last) && last.State == LyricsState.Unavailable)
                _cache.Remove(_lastKey);
            _lastKey = key;
            if (_cache.TryGetValue(key, out var hit)) return hit;
            http = _http ??= CreateClient();
        }

        LyricsResult result;
        try
        {
            var seconds = Math.Round(s.Duration.TotalSeconds).ToString(CultureInfo.InvariantCulture);
            var query = $"api/get?track_name={Uri.EscapeDataString(s.Title)}&artist_name={Uri.EscapeDataString(s.Artist)}"
                      + (s.Album.Length > 0 ? $"&album_name={Uri.EscapeDataString(s.Album)}" : "")
                      + (s.Duration > TimeSpan.Zero ? $"&duration={seconds}" : "");
            using (var response = await http.GetAsync(query).ConfigureAwait(false))
            {
                string? body = response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync().ConfigureAwait(false) : null;
                result = FromGetResponse(key, response.StatusCode, body);
            }

            if (result.State == LyricsState.NotFound && s.Duration > TimeSpan.Zero)
            {
                // Album names often differ ("Remastered 2011"); one broader search, matched on length.
                var search = $"api/search?track_name={Uri.EscapeDataString(s.Title)}&artist_name={Uri.EscapeDataString(s.Artist)}";
                using var response = await http.GetAsync(search).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    var match = PickSearchMatch(await response.Content.ReadAsStringAsync().ConfigureAwait(false), s.Duration.TotalSeconds);
                    if (match != null) result = FromGetResponse(key, HttpStatusCode.OK, match);
                }
                else if ((int)response.StatusCode >= 500) result = LyricsResult.Of(key, LyricsState.Unavailable);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            Log.Warn($"Lyrics lookup failed: {ex.GetType().Name}");
            result = LyricsResult.Of(key, LyricsState.Unavailable);
        }

        lock (_gate) _cache[key] = result;
        return result;
    }

    /// <summary>Reads an /api/get answer (or one /api/search entry) into what the tab shows.</summary>
    internal static LyricsResult FromGetResponse(string key, HttpStatusCode status, string? json)
    {
        if (status == HttpStatusCode.NotFound) return LyricsResult.Of(key, LyricsState.NotFound);
        if (status != HttpStatusCode.OK || json == null) return LyricsResult.Of(key, LyricsState.Unavailable);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return LyricsResult.Of(key, LyricsState.Unavailable);
            if (root.TryGetProperty("instrumental", out var inst) && inst.ValueKind == JsonValueKind.True)
                return LyricsResult.Of(key, LyricsState.NotFound);

            string synced = Text(root, "syncedLyrics");
            if (synced.Length > 0)
            {
                var lines = Lrc.Parse(synced);
                if (lines.Count > 0) return new LyricsResult(key, LyricsState.Synced, lines, Text(root, "plainLyrics"));
            }
            string plain = Text(root, "plainLyrics");
            return plain.Trim().Length > 0
                ? new LyricsResult(key, LyricsState.Plain, Array.Empty<LyricLine>(), plain.Trim())
                : LyricsResult.Of(key, LyricsState.NotFound);
        }
        catch (JsonException)
        {
            return LyricsResult.Of(key, LyricsState.Unavailable);
        }
    }

    /// <summary>The first /api/search entry within 3 s of the song's length, as its own JSON object; null if none.</summary>
    internal static string? PickSearchMatch(string json, double durationSeconds)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object
                    && item.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number
                    && Math.Abs(d.GetDouble() - durationSeconds) <= 3)
                    return item.GetRawText();
            }
        }
        catch (JsonException) { }
        return null;
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static HttpClient CreateClient()
    {
        var http = new HttpClient(new SocketsHttpHandler { UseCookies = false }) { BaseAddress = new Uri(Site), Timeout = Timeout };
        var version = typeof(LyricsService).Assembly.GetName().Version?.ToString(3) ?? "3";
        // LRCLIB asks clients to name themselves; this names the app, never the user.
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"DynamicIsland/{version} (+https://github.com/febin-ani/DynamicIsland-Windows)");
        return http;
    }

    public void Dispose()
    {
        lock (_gate) { _http?.Dispose(); _http = null; }
    }
}
