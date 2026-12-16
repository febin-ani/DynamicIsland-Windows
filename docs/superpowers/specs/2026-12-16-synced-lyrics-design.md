# Synced lyrics on the island (3.2)

Status: approved 2026-12-16. Size: project (new service, network access, new tab, first tests).
Last 3.2 feature (gestures and Spotlight were dropped; magnifier controls and file shelf are done).

## Why

Follow the playing song's lyrics line by line on the island, over colors taken from the cover,
like other notch apps do.

## Goals

- A **Lyrics** tab in the expanded island, right after Now Playing.
- Time-synced lyrics: about three lines visible, the current line white, the others dimmed;
  scrolls smoothly with playback and follows seeking and pausing.
- Plain (untimed) lyrics, when that is all there is, as a scrollable list.
- Background: a slow, shifting gradient built from the cover's main color (`MediaSnapshot.Accent`).
- Opt-in: a Settings switch, **off by default**: "Show synced lyrics (looks up songs on lrclib.net)".

## Non-goals

- Spotify Canvas videos (private Spotify API needing the user's login cookie; against Spotify's terms).
- Lyrics on the collapsed pill.
- Lyrics for videos or anything without an artist.
- Storing lyrics on disk.

## Anti-goals

- Any network request while the setting is off. The README promise must stay true for those users.
- Sending anything about the user (no identifiers, no account, no cookies). Only the song's
  title, artist, album and length go to lrclib.net, plus a User-Agent naming the app and version.
- Error pop-ups, retry loops or hammering the server.

## Behaviour

- Tab visibility: only while the setting is on **and** the current media is a song with an artist.
  If the tab is selected when that stops being true, fall back to Now Playing.
- Lookup: once per song change (key: title + artist + album + duration). Results, including
  "not found", are cached in memory for the app's lifetime.
- Source: LRCLIB `GET https://lrclib.net/api/get?track_name=&artist_name=&album_name=&duration=`
  (duration in whole seconds). Response fields used: `syncedLyrics` (LRC text), `plainLyrics`,
  `instrumental`. On 404, one `GET /api/search?track_name=&artist_name=` and the first result within
  3 s of the song's length (album names often differ, e.g. "Remastered"); otherwise not found.
- States shown in the tab: loading, synced, plain, "No lyrics found" (404, or instrumental / empty),
  "Lyrics unavailable" (offline, timeout, server error).
- A short timeout (about 8 s); a failed lookup is not retried for that song until the song changes again.
- Current line follows `MediaSnapshot.LivePosition`.

## README

Privacy section: the app makes no network requests unless lyrics are turned on, and then only to
look up the playing song on lrclib.net.

## Approaches considered

1. **LRCLIB, own LRC parser, Lyrics tab** (chosen). Free, no account or key, returns time-synced LRC.
2. Spotify's lyrics endpoint: private API with the user's login cookie. Rejected (terms, breakage, credentials).
3. Musixmatch API: needs a key and a paid plan for synced lyrics. Rejected.

## Tests

The project's first automated test project: LRC parsing (timestamps, multiple stamps per line,
offsets, blank and metadata lines) and current-line lookup by position.

## Left to the builder

- Exact gradient animation (colors derived from Accent, speed), within "slow, shifting".
- Scrolling animation details.
- Where the settings switch sits in SettingsWindow.
- Test framework choice (xUnit is fine).
