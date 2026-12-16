using DynamicIsland.Services.Lyrics;
using Xunit;

namespace DynamicIsland.Tests;

public class LrcTests
{
    [Fact]
    public void ParsesTimestampsInOrder()
    {
        var l = Lrc.Parse("[00:12.50]b\n[00:01.00]a");
        Assert.Equal(new[] { "a", "b" }, l.Select(x => x.Text));
        Assert.Equal(TimeSpan.FromMilliseconds(12500), l[1].Time);
    }

    [Fact]
    public void MultipleStampsOnOneLine() =>
        Assert.Equal(2, Lrc.Parse("[00:01.00][00:05.00]chorus").Count(x => x.Text == "chorus"));

    [Fact]
    public void AppliesOffset() => // positive offset = lyrics earlier
        Assert.Equal(TimeSpan.FromMilliseconds(500), Lrc.Parse("[offset:+500]\n[00:01.00]a")[0].Time);

    [Fact]
    public void SkipsMetadataAndJunk() =>
        Assert.Single(Lrc.Parse("[ar:Someone]\n[ti:Song]\nnot a lyric\n[00:02.00]a"));

    [Fact]
    public void AcceptsNoFractionAndThreeDigitMs()
    {
        var l = Lrc.Parse("[00:02]a\n[00:03.250]b");
        Assert.Equal(TimeSpan.FromSeconds(2), l[0].Time);
        Assert.Equal(TimeSpan.FromMilliseconds(3250), l[1].Time);
    }

    [Fact]
    public void KeepsBlankLinesAsPauses() =>
        Assert.Equal("", Lrc.Parse("[00:01.00]a\n[00:04.00]\n[00:06.00]b")[1].Text);

    [Fact]
    public void IndexAtFindsCurrentLine()
    {
        var l = Lrc.Parse("[00:01.00]a\n[00:04.00]b");
        Assert.Equal(-1, Lrc.IndexAt(l, TimeSpan.FromSeconds(0.5)));
        Assert.Equal(0, Lrc.IndexAt(l, TimeSpan.FromSeconds(3.99)));
        Assert.Equal(1, Lrc.IndexAt(l, TimeSpan.FromSeconds(60)));
    }

    [Fact]
    public void EmptyInputGivesNoLines() => Assert.Empty(Lrc.Parse(""));
}
