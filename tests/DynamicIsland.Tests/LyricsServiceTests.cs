using System.Net;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Services.Lyrics;
using Xunit;

namespace DynamicIsland.Tests;

public class LyricsServiceTests
{
    private static MediaSnapshot Song(string title) => new(
        title, "X", "Spotify", IsPlaying: true, IsVideo: false,
        TimeSpan.Zero, TimeSpan.FromSeconds(180), DateTimeOffset.Now,
        CanSeek: true, CanNext: true, CanPrevious: true, Artwork: null, Accent: Colors.White);

    [Fact]
    public void SyncedWins()
    {
        var r = LyricsService.FromGetResponse("k", HttpStatusCode.OK, """{"syncedLyrics":"[00:01.00]a","plainLyrics":"a","instrumental":false}""");
        Assert.Equal(LyricsState.Synced, r.State);
        Assert.Single(r.Lines);
    }

    [Fact]
    public void PlainWhenNoSynced() =>
        Assert.Equal(LyricsState.Plain, LyricsService.FromGetResponse("k", HttpStatusCode.OK, """{"syncedLyrics":null,"plainLyrics":"a\nb","instrumental":false}""").State);

    [Fact]
    public void InstrumentalIsNotFound() =>
        Assert.Equal(LyricsState.NotFound, LyricsService.FromGetResponse("k", HttpStatusCode.OK, """{"syncedLyrics":null,"plainLyrics":null,"instrumental":true}""").State);

    [Fact]
    public void Status404IsNotFound() =>
        Assert.Equal(LyricsState.NotFound, LyricsService.FromGetResponse("k", HttpStatusCode.NotFound, null).State);

    [Fact]
    public void ServerErrorIsUnavailable() =>
        Assert.Equal(LyricsState.Unavailable, LyricsService.FromGetResponse("k", HttpStatusCode.InternalServerError, null).State);

    [Fact]
    public void BadJsonIsUnavailable() =>
        Assert.Equal(LyricsState.Unavailable, LyricsService.FromGetResponse("k", HttpStatusCode.OK, "{oops").State);

    [Fact]
    public void PicksSearchResultWithinThreeSeconds()
    {
        var json = """[{"duration":200,"syncedLyrics":"[00:01.00]far"},{"duration":181.5,"syncedLyrics":"[00:01.00]near"}]""";
        Assert.Contains("near", LyricsService.PickSearchMatch(json, 180));
        Assert.Null(LyricsService.PickSearchMatch(json, 100));
    }

    [Fact]
    public void StaleResultIgnored() => // keys differ when any part of the song differs
        Assert.NotEqual(LyricsService.KeyOf(Song("A")), LyricsService.KeyOf(Song("B")));
}
