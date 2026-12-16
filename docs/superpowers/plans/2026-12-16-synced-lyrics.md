# Synced Lyrics Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An opt-in Lyrics tab on the expanded island that shows the playing song's time-synced lyrics from LRCLIB over a gradient from the cover's color.

**Architecture:** A pure LRC parser (`Services/Lyrics/Lrc.cs`, unit-tested), a lookup service (`Services/Lyrics/LyricsService.cs`) that talks to lrclib.net only when the setting is on and caches results in memory, and a new tab in `UI/IslandWindow` that follows `MediaSnapshot.LivePosition`. A new xUnit test project is the repo's first.

**Tech Stack:** .NET 8 WPF (`net8.0-windows10.0.19041.0`), `System.Net.Http.HttpClient`, `System.Text.Json`, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-16-synced-lyrics-design.md`

## Global Constraints

- Setting `AppSettings.ShowLyrics`, default `false`. With it off, no `HttpClient` is created and no request is made.
- Setting label, verbatim: `Show synced lyrics (looks up songs on lrclib.net)`.
- Only title, artist, album and duration (whole seconds) are sent. User-Agent: `DynamicIsland/<assembly version> (+https://github.com/febin-ani/DynamicIsland-Windows)`. No cookies, no other headers carrying data.
- Request timeout 8 s. A song whose lookup failed is not retried until the song changes again. Never loop.
- Status copy, verbatim: `Looking up lyrics…`, `No lyrics found`, `Lyrics unavailable`.
- Lyrics never logged; log only exception type names.
- No new NuGet packages in the app project. The test project may use xunit, xunit.runner.visualstudio, Microsoft.NET.Test.Sdk.
- Commits: plain messages, no Co-Authored-By or Claude lines.
- Lyrics tab only while the setting is on and the snapshot is a song with an artist (`!IsVideo && !AudioOnly && Artist != ""`).

## Review Focus

1. **Five tabs plus the battery badge in a 410 px island:** the header must still fit on one line at 100 % and 150 % scaling. Task 4 checks this on screen; shorten tab padding rather than drop the battery badge.
2. **Album names that don't match LRCLIB** ("Song – Remastered 2011", "Deluxe Edition"): `/api/get` 404s. Ruling: on a 404 from `/api/get`, make one `/api/search?track_name=&artist_name=` call and take the first result whose duration is within 3 s. Pinned by Task 2's `PicksSearchResultWithinThreeSeconds` test.
3. **Seeking backwards, pausing, and songs changing while a lookup is in flight:** a stale response must not overwrite the new song's lyrics. Pinned by Task 2's `StaleResultIgnored` test (key check) and checked on screen in Task 4.
4. **LRC quirks:** several stamps on one line, `[offset:+500]`, metadata tags (`[ar:]`, `[ti:]`), `[mm:ss]` without fraction, 3-digit milliseconds, blank lyric lines. Pinned by Task 1 tests.
5. **Setting turned off while the tab is open:** the tab hides, the view falls back to Now Playing, any in-flight lookup result is discarded. Checked on screen in Task 4.

---

### Task 1: LRC parser and the test project

**Files:**
- Create: `Services/Lyrics/Lrc.cs`
- Create: `tests/DynamicIsland.Tests/DynamicIsland.Tests.csproj`, `tests/DynamicIsland.Tests/LrcTests.cs`
- Modify: `DynamicIsland.csproj` (exclude `tests/**` from the app's compile glob; `InternalsVisibleTo DynamicIsland.Tests`)

**Interfaces:**
- Produces: `internal sealed record LyricLine(TimeSpan Time, string Text);`
  `internal static class Lrc { public static IReadOnlyList<LyricLine> Parse(string lrc); public static int IndexAt(IReadOnlyList<LyricLine> lines, TimeSpan position); }`
  `IndexAt` returns the index of the last line whose `Time <= position`, or `-1` before the first line.

- [ ] **Step 1: Create the test project** targeting `net8.0-windows10.0.19041.0`, `UseWPF` true, referencing `../../DynamicIsland.csproj`. In `DynamicIsland.csproj` add `<Compile Remove="tests/**" />`, `<None Remove="tests/**" />`, `<Page Remove="tests/**" />` and `<InternalsVisibleTo Include="DynamicIsland.Tests" />`.

- [ ] **Step 2: Write failing tests in `LrcTests.cs`**

```csharp
[Fact] public void ParsesTimestampsInOrder() {
    var l = Lrc.Parse("[00:12.50]b\n[00:01.00]a");
    Assert.Equal(new[] { "a", "b" }, l.Select(x => x.Text));
    Assert.Equal(TimeSpan.FromMilliseconds(12500), l[1].Time);
}
[Fact] public void MultipleStampsOnOneLine() =>
    Assert.Equal(2, Lrc.Parse("[00:01.00][00:05.00]chorus").Count(x => x.Text == "chorus"));
[Fact] public void AppliesOffset() =>   // positive offset = lyrics earlier
    Assert.Equal(TimeSpan.FromMilliseconds(500), Lrc.Parse("[offset:+500]\n[00:01.00]a")[0].Time);
[Fact] public void SkipsMetadataAndJunk() =>
    Assert.Single(Lrc.Parse("[ar:Someone]\n[ti:Song]\nnot a lyric\n[00:02.00]a"));
[Fact] public void AcceptsNoFractionAndThreeDigitMs() {
    var l = Lrc.Parse("[00:02]a\n[00:03.250]b");
    Assert.Equal(TimeSpan.FromSeconds(2), l[0].Time);
    Assert.Equal(TimeSpan.FromMilliseconds(3250), l[1].Time);
}
[Fact] public void KeepsBlankLinesAsPauses() =>
    Assert.Equal("", Lrc.Parse("[00:01.00]a\n[00:04.00]\n[00:06.00]b")[1].Text);
[Fact] public void IndexAtFindsCurrentLine() {
    var l = Lrc.Parse("[00:01.00]a\n[00:04.00]b");
    Assert.Equal(-1, Lrc.IndexAt(l, TimeSpan.FromSeconds(0.5)));
    Assert.Equal(0, Lrc.IndexAt(l, TimeSpan.FromSeconds(3.99)));
    Assert.Equal(1, Lrc.IndexAt(l, TimeSpan.FromSeconds(60)));
}
[Fact] public void EmptyInputGivesNoLines() => Assert.Empty(Lrc.Parse(""));
```

- [ ] **Step 3: Run** `dotnet test tests/DynamicIsland.Tests` — expected: build error / FAIL (`Lrc` not defined).
- [ ] **Step 4: Implement `Lrc`** with one compiled regex for `[mm:ss(.xx|.xxx)?]` stamps; offset clamps times at zero; result sorted by time (stable).
- [ ] **Step 5: Run** `dotnet test tests/DynamicIsland.Tests` — expected: 8 passed. Also `dotnet build DynamicIsland.csproj -c Release` — 0 warnings, 0 errors.
- [ ] **Step 6: Commit** `Lyrics: LRC parser with the project's first tests`

### Task 2: Lyrics lookup service

**Files:**
- Create: `Services/Lyrics/LyricsService.cs`
- Modify: `Services/MediaService.cs` (add `string Album = ""` as the last optional `MediaSnapshot` parameter, filled from `AlbumTitle`)
- Test: `tests/DynamicIsland.Tests/LyricsServiceTests.cs`

**Interfaces:**
- Consumes: `Lrc.Parse`.
- Produces:
  `internal enum LyricsState { Loading, Synced, Plain, NotFound, Unavailable }`
  `internal sealed record LyricsResult(string Key, LyricsState State, IReadOnlyList<LyricLine> Lines, string Plain);`
  `internal sealed class LyricsService : IDisposable { public static string KeyOf(MediaSnapshot s); public Task<LyricsResult> GetAsync(MediaSnapshot s); internal static LyricsResult FromGetResponse(string key, HttpStatusCode status, string? json); internal static string? PickSearchMatch(string json, double durationSeconds); }`
  `KeyOf` = `title|artist|album|round(duration seconds)`, lower-cased. The caller compares `result.Key` to the current song's key and drops stale results.

- [ ] **Step 1: Write failing tests**

```csharp
[Fact] public void SyncedWins() {
    var r = LyricsService.FromGetResponse("k", HttpStatusCode.OK, """{"syncedLyrics":"[00:01.00]a","plainLyrics":"a","instrumental":false}""");
    Assert.Equal(LyricsState.Synced, r.State); Assert.Single(r.Lines);
}
[Fact] public void PlainWhenNoSynced() =>
    Assert.Equal(LyricsState.Plain, LyricsService.FromGetResponse("k", HttpStatusCode.OK, """{"syncedLyrics":null,"plainLyrics":"a\nb","instrumental":false}""").State);
[Fact] public void InstrumentalIsNotFound() =>
    Assert.Equal(LyricsState.NotFound, LyricsService.FromGetResponse("k", HttpStatusCode.OK, """{"syncedLyrics":null,"plainLyrics":null,"instrumental":true}""").State);
[Fact] public void Status404IsNotFound() =>
    Assert.Equal(LyricsState.NotFound, LyricsService.FromGetResponse("k", HttpStatusCode.NotFound, null).State);
[Fact] public void ServerErrorIsUnavailable() =>
    Assert.Equal(LyricsState.Unavailable, LyricsService.FromGetResponse("k", HttpStatusCode.InternalServerError, null).State);
[Fact] public void BadJsonIsUnavailable() =>
    Assert.Equal(LyricsState.Unavailable, LyricsService.FromGetResponse("k", HttpStatusCode.OK, "{oops").State);
[Fact] public void PicksSearchResultWithinThreeSeconds() {
    var json = """[{"duration":200,"syncedLyrics":"[00:01.00]far"},{"duration":181.5,"syncedLyrics":"[00:01.00]near"}]""";
    Assert.Equal("[00:01.00]near", LyricsService.PickSearchMatch(json, 180));
    Assert.Null(LyricsService.PickSearchMatch(json, 100));
}
[Fact] public void StaleResultIgnored() =>   // keys differ when any part of the song differs
    Assert.NotEqual(LyricsService.KeyOf(Song("A")), LyricsService.KeyOf(Song("B")));
```
(`Song(title)` is a test helper building a `MediaSnapshot` with artist "X", duration 180 s.)

- [ ] **Step 2: Run** tests — expected FAIL (types missing).
- [ ] **Step 3: Implement.** One lazily created `HttpClient` (`Timeout` 8 s, `BaseAddress https://lrclib.net/`, User-Agent per Global Constraints, `UseCookies = false`). `GetAsync`: cached result by key if present; else `GET api/get` with `track_name`, `artist_name`, `album_name` (omitted when empty), `duration`; on 404 one `GET api/search` using `PickSearchMatch` (a match goes through the same synced/plain interpretation); any `HttpRequestException`, `TaskCanceledException` or JSON error → `Unavailable`. Cache every final result (including `NotFound` and `Unavailable`) for the app's lifetime; `Unavailable` is evicted when a different song is requested, so returning to the song later retries once.
- [ ] **Step 4: Run** tests — expected all pass; app Release build 0 warnings.
- [ ] **Step 5: Commit** `Lyrics: look up songs on LRCLIB, cached in memory`

### Task 3: Setting and README

**Files:**
- Modify: `Services/Settings.cs` (`public bool ShowLyrics { get; set; } = false;`)
- Modify: `UI/SettingsWindow.xaml` (new section `Lyrics` after "Notifications on the island", one CheckBox `ShowLyrics` with the exact label), `UI/SettingsWindow.xaml.cs` (load, include in the save-on-click loop, raise a change the island can see)
- Modify: `README.md` Privacy section

**Interfaces:**
- Produces: `AppSettings` already flows to the island; add `internal event Action? Changed;` on `AppSettings` raised by `Save()` so `IslandWindow` can react without a restart (if the window already re-reads settings another way, use that and note it).

- [ ] **Step 1:** Add setting, checkbox, change event.
- [ ] **Step 2:** README Privacy: replace the "Nothing is sent anywhere" bullet with: `- **Nothing is sent anywhere** unless you turn on synced lyrics in Settings. Then, for each song, its title, artist, album and length are looked up on [lrclib.net](https://lrclib.net); nothing about you is sent.` Add a Lyrics line to the features list.
- [ ] **Step 3:** Release build, 0 warnings. Open Settings in the test build: the box is unchecked on a fresh settings file, and ticking it writes `"ShowLyrics": true`.
- [ ] **Step 4: Commit** `Lyrics: opt-in setting, off by default; README privacy note`

### Task 4: Lyrics tab

**Files:**
- Modify: `UI/IslandWindow.xaml` (tab `LyricsTab` "Lyrics" after Now Playing; `LyricsView` grid), `UI/IslandWindow.xaml.cs`

**Interfaces:**
- Consumes: `LyricsService.GetAsync/KeyOf`, `LyricsResult`, `Lrc.IndexAt`, `AppSettings.ShowLyrics`, `AppSettings.Changed`.
- Produces: `Tab.Lyrics` in the `Tab` enum.

- [ ] **Step 1: View.** `LyricsView`: a background `Border` with a `LinearGradientBrush` (3 stops from the accent: accent darkened ~55 %, accent darkened ~75 %, near-black) whose `StartPoint`/`EndPoint` animate slowly back and forth (~12 s, `AutoReverse`, `RepeatBehavior=Forever`, only while the view is visible); an `ItemsControl` of lines in a `ScrollViewer` with hidden scrollbars; a centred status `TextBlock` for the three status strings. Lines: 15 px SemiBold, white; non-current lines at opacity 0.4; about three lines visible.
- [ ] **Step 2: Tab rules.** `LyricsTab.Visibility` per Global Constraints, recomputed in `OnMediaChanged` and on `AppSettings.Changed`. If the Lyrics tab is selected when it must hide, `SelectTab(Tab.Media)`.
- [ ] **Step 3: Lookup.** In `OnMediaChanged`, when the key changes and the setting is on: show `Looking up lyrics…`, `await _lyrics.GetAsync(s)`, then apply only if `result.Key == LyricsService.KeyOf(_nowPlaying)` and the setting is still on.
- [ ] **Step 4: Follow playback.** While `LyricsView` is visible and lyrics are synced, a 200 ms `DispatcherTimer` computes `Lrc.IndexAt(lines, _nowPlaying.LivePosition)`; on change, fade the previous line to 0.4, the new to 1.0, and animate the scroll so the current line sits on the middle row (~250 ms ease-out). Plain lyrics: no timer, user scrolls with the wheel (the window's wheel-for-volume already skips list views; include `LyricsView`). Stop the timer when the view hides or the island collapses.
- [ ] **Step 5: Verify on screen** with the test build (installed copy closed with `--quit`, restored afterwards): setting off → no Lyrics tab and no lrclib traffic (`Get-NetTCPConnection` shows none to lrclib's address); setting on with a Spotify song → tab appears, lines advance in time, seek back/forward jumps correctly, pause holds the line; YouTube video → no tab; unknown song → `No lyrics found`; network off → `Lyrics unavailable`; switching songs mid-lookup shows the new song's lyrics; header fits on one line (Review Focus 1); turning the setting off while on the tab returns to Now Playing.
- [ ] **Step 6:** `dotnet test tests/DynamicIsland.Tests` all pass; Release build 0 warnings.
- [ ] **Step 7: Commit** `Lyrics tab: synced lines over the cover's colors`
