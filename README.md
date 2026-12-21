<div align="center">

<img src="docs/images/icon.png" width="96" alt="Dynamic Island icon">

# Dynamic Island for Windows

**A little black pill at the top of your screen that shows what's playing, your volume, battery and clipboard, then morphs open when you need it.**

[![Download](https://img.shields.io/github/v/release/febin-ani/DynamicIsland-Windows?label=Download&style=for-the-badge&color=000000)](https://github.com/febin-ani/DynamicIsland-Windows/releases/latest)
&nbsp;
![Windows 10 | 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge&logo=windows11&logoColor=white)
&nbsp;
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
&nbsp;
![License: MIT](https://img.shields.io/badge/License-MIT-34C759?style=for-the-badge)

<img src="docs/images/hero.png" alt="The island going from idle, to now playing, to expanded" width="100%">

</div>

---

## ✨ Highlights

- 🎵 **Now Playing for everything.** Spotify, YouTube in any browser, video players, podcasts. Apps that don't report to Windows' media controls are still caught from their sound.
- 🖼️ **Artwork banner.** The album cover or video thumbnail fills the island when it opens.
- 🎤 **Synced lyrics.** Turn them on in Settings and the playing song's lyrics follow along over its cover's colors.
- 🟢 **Camera and mic dots.** A green dot while the camera is on, an orange one while any app records from the mic. Hover to see which apps.
- ⚫ **Rests as a circle.** When nothing is happening the island shrinks to a small dot.
- 🔊 **Live toasts.** Volume, charger plugged in or out, low battery, copied text.
- 📋 **Clipboard history.** Your last 20 copied texts, kept in memory only.
- 🗂️ **File shelf.** Drop files on the island, then drag them into another app when you need them.
- 🔍 **Magnifier.** A live lens and a presentation zoom, with zoom and stop buttons right on the island.
- 🎨 **Color picker.** Grab any color on screen as a hex code.
- 📌 **Always on top.** Stays above every app, even fullscreen video.
- 🪶 **Light.** Native WPF with smooth spring animations, a small download and no background services.

---

## 📸 A closer look

<table>
<tr>
<td align="center" width="50%">
<img src="docs/images/spotify-expanded.png" alt="Expanded with a Spotify song"><br>
<b>Spotify.</b> Cover banner, seekable progress, play / pause / next.
</td>
<td align="center" width="50%">
<img src="docs/images/youtube-expanded.png" alt="Expanded with a YouTube video"><br>
<b>YouTube.</b> 16:9 thumbnail, channel name, in any browser.
</td>
</tr>
<tr>
<td align="center">
<img src="docs/images/spotify-compact.png" alt="Compact now playing with Spotify"><br>
<b>Compact.</b> Title and level bars tinted with the cover's color.
</td>
<td align="center">
<img src="docs/images/youtube-compact.png" alt="Compact now playing with YouTube"><br>
<b>Any source.</b> Browsers, players, podcasts.
</td>
</tr>
<tr>
<td align="center">
<img src="docs/images/expanded-tools.png" alt="Tools tab"><br>
<b>Tools.</b> Magnifier lens, presentation zoom, color picker.
</td>
<td align="center">
<img src="docs/images/idle.png" alt="Idle pill"><br>
<b>Idle.</b> A small pill that stays out of your way.
</td>
</tr>
</table>

---

## 🚀 Install

1. Download **`DynamicIsland-Setup-x.y.z.exe`** from the [latest release](https://github.com/febin-ani/DynamicIsland-Windows/releases/latest).
2. Run it. **No admin rights needed**: it installs just for you.
3. The island appears at the top of your screen. That's it.

> [!NOTE]
> If your PC doesn't have the **.NET 8 Desktop Runtime**, setup downloads and installs it from Microsoft for you. That one step asks for admin approval, because the runtime is shared by the whole PC.

**Updating:** run a newer setup over the old one, even while the island is running.
**Uninstalling:** go to **Settings → Apps → Installed apps → Dynamic Island**. It asks whether to keep your settings.

---

## 🖱️ Using it

| Do this | To |
|---|---|
| **Hover** over the island | Open it |
| **Scroll** on the island | Change the volume |
| **Right-click** the island | Open Settings |
| **Drag files** onto the island | Keep them on the Shelf; drag them out again to copy them into another app |
| Click the **tray icon** | Settings, hide / show, tools, quit |

### ⌨️ Shortcuts

| Keys | Action |
|---|---|
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>I</kbd> | Show or hide the island |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>C</kbd> | Clipboard history |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>X</kbd> | Pick a color from the screen (copies the hex code) |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>L</kbd> | Magnifier lens on / off |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Z</kbd> | Presentation zoom on / off |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>+</kbd> / <kbd>-</kbd> | Zoom in / out (also <kbd>↑</kbd> / <kbd>↓</kbd>) |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>M</kbd> | Switch between lens and presentation zoom |
| <kbd>Esc</kbd> or <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>0</kbd> | Stop magnifying |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>S</kbd> | Settings |

---

## 🎵 How Now Playing works

The island picks what to show in this order:

1. **Apps that report to Windows' media controls**: Spotify, YouTube in Chrome / Edge / Brave / Firefox / Opera, Media Player and most others. These get the **full view**: artwork, progress bar, seeking and controls. If several apps have media, the one actually playing wins.
2. **Anything else making sound** for more than a second: a browser that doesn't report, VLC 3, a game, any player. The island shows the app's icon and a title taken from its window. For example, `Lo-fi beats - YouTube - Brave` becomes **Lo-fi beats** · *YouTube*. Windows offers no way to pause these apps from outside, so the button brings their window to the front instead.

> [!TIP]
> Not showing up? Make sure the video or song is actually playing with sound. Browsers only report media to Windows while it's audible, and a muted tab looks like silence.

---

## 🔍 Magnifier

- **Lens** (<kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>L</kbd>): a live loupe follows your cursor while the rest of the screen dims. It's click-through, so you keep working underneath, and it's hidden from screen capture, so it never magnifies itself.
- **Presentation zoom** (<kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Z</kbd>): freezes the screen under your cursor and zooms in. Move to pan, scroll to zoom, <kbd>Esc</kbd> to exit.
- **Zoom steps:** 125% → 150% → 200% → 300% → 400% → 500%. The island shows the current level, with − / + buttons and ✕ to stop. Handy when your hands are off the keyboard mid-presentation.

---

## ⚙️ Settings

Right-click the island to open Settings. Every option saves the moment you change it.

- **Start with Windows**
- **Shrink to a small circle when idle** (on by default)
- **Expand on hover**
- **Stay on top of every app, even fullscreen video** (on by default)
- **Hide during fullscreen apps and games** (only when the option above is off)
- **Toasts:** volume, battery, copied text
- **Show synced lyrics** (off by default; looks songs up on lrclib.net)

> [!NOTE]
> Games running in *exclusive* fullscreen mode draw over every window, so nothing can appear above them. Borderless and windowed games are fine.

---

## 🔒 Privacy

- Clipboard history stays **in memory only** and is gone when the app closes.
- The file shelf keeps **only where your files are**, in memory. It never copies or moves them, and it's empty again after a restart.
- Text that password managers mark as private is **never recorded**.
- The camera and mic dots only check **whether** they're in use: the webcam's power state and Windows' list of recording apps. Nothing is recorded or opened.
- **Nothing is sent anywhere** unless you turn on synced lyrics in Settings. Then, for each song, its title, artist, album and length are looked up on [lrclib.net](https://lrclib.net). No account, cookies or identifiers are sent, though like any website lrclib.net sees your IP address.

| What | Where |
|---|---|
| Settings | `%APPDATA%\DynamicIsland\settings.json` |
| Error log | `%LOCALAPPDATA%\DynamicIsland\log.txt` |

---

## 💻 Requirements

- Windows 10 version 2004 (build 19041) or newer, or Windows 11, 64-bit
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (setup installs it if missing)

---

<details>
<summary><b>🛠️ Building from source</b></summary>

<br>

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
# Run it
dotnet run

# Build DynamicIsland.exe into .\publish
dotnet publish -c Release -o publish
```

**Installer** (needs [Inno Setup 6.5+](https://jrsoftware.org/isinfo.php): `winget install JRSoftware.InnoSetup`):

```powershell
pwsh installer\build-installer.ps1
```

This writes `dist\DynamicIsland-Setup-<version>.exe`. The version comes from `<Version>` in `DynamicIsland.csproj`.

`DynamicIsland.exe --quit` closes a running copy cleanly; setup uses it before upgrading or uninstalling.

### Project layout

```
App.xaml(.cs)                  Startup, single instance, tray icon, crash logging
UI/IslandWindow                The island: shapes, states, toasts, media card, tabs
UI/Spring.cs                   Spring physics for the morph animation
UI/Magnifier.cs                Live lens, dimmer, presentation zoom
UI/EyedropperOverlay.cs        Color picker
UI/SettingsWindow              Settings
Services/MediaService          Windows media sessions (Spotify, browsers, players)
Services/AudioActivityService  Apps making sound that don't report media
Services/VolumeService         Master volume via Core Audio
Services/BatteryService        Charger and battery events
Services/ClipboardWatcher      Clipboard listener and in-memory history
Interop/                       Win32 and Core Audio declarations
installer/                     Inno Setup script and build script
```

</details>

---

<div align="center">

**MIT License** © 2026 Febin

If you like it, a ⭐ on the repo is appreciated.

</div>
