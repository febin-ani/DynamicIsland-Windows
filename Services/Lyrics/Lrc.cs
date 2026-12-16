using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DynamicIsland.Services.Lyrics;

/// <summary>One line of time-synced lyrics. An empty <see cref="Text"/> is an instrumental gap.</summary>
internal sealed record LyricLine(TimeSpan Time, string Text);

/// <summary>Reads LRC, the "[mm:ss.xx] words" format LRCLIB returns for synced lyrics.</summary>
internal static class Lrc
{
    private static readonly Regex Stamp = new(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);
    private static readonly Regex Offset = new(@"^\s*\[offset:\s*([+-]?\d+)\s*\]", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static IReadOnlyList<LyricLine> Parse(string lrc)
    {
        var lines = new List<LyricLine>();
        if (string.IsNullOrEmpty(lrc)) return lines;

        // [offset:+N] shifts every line N ms earlier (negative: later).
        var offset = TimeSpan.Zero;
        var raw = lrc.Replace("\r\n", "\n").Split('\n');
        foreach (var line in raw)
        {
            var m = Offset.Match(line);
            if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int ms))
                offset = TimeSpan.FromMilliseconds(ms);
        }

        foreach (var line in raw)
        {
            // Stamps sit at the start; a line can carry several ("[00:10][00:50]chorus").
            int pos = 0;
            var times = new List<TimeSpan>();
            Match s;
            while ((s = Stamp.Match(line, pos)).Success && s.Index == pos)
            {
                times.Add(ToTime(s) - offset);
                pos += s.Length;
            }
            if (times.Count == 0) continue; // metadata ([ar:], [ti:]) or junk

            string text = line[pos..].Trim();
            foreach (var t in times)
                lines.Add(new LyricLine(t < TimeSpan.Zero ? TimeSpan.Zero : t, text));
        }

        return lines.OrderBy(l => l.Time).ToList(); // OrderBy is stable
    }

    /// <summary>The line being sung at <paramref name="position"/>: the last one that has started, or -1 before the first.</summary>
    public static int IndexAt(IReadOnlyList<LyricLine> lines, TimeSpan position)
    {
        int lo = 0, hi = lines.Count - 1, found = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (lines[mid].Time <= position) { found = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        return found;
    }

    private static TimeSpan ToTime(Match s)
    {
        int min = int.Parse(s.Groups[1].Value, CultureInfo.InvariantCulture);
        int sec = int.Parse(s.Groups[2].Value, CultureInfo.InvariantCulture);
        int ms = 0;
        if (s.Groups[3].Success)
        {
            var f = s.Groups[3].Value;
            ms = int.Parse(f, CultureInfo.InvariantCulture) * (f.Length == 1 ? 100 : f.Length == 2 ? 10 : 1);
        }
        return new TimeSpan(0, 0, min, sec, ms);
    }
}
