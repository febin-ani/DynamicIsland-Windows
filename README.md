# Dynamic Island for Windows

A small, fast Dynamic Island for Windows 10 and 11, written in C# / WPF on .NET 8.

It sits at the top of your main screen as a black pill and changes shape with spring physics to show what's going on:

| State | What it shows |
|---|---|
| **Idle** | A small pill. Hover or click it to open. |
| **Now playing** | Anything Windows knows is playing: music (Spotify, Apple Music, Media Player), YouTube and other video or audio sites in Chrome, Edge, Brave, Firefox and Opera, video players, podcasts. Shows the artwork (16:9 for videos), title, artist or channel, and level bars tinted with the artwork's color. If several apps have media, the one actually playing wins. |
| **Banner** | When expanded, the cover or video thumbnail fills the island behind the controls, softly blurred. |
| **Always on top** | On by default: the island stays above every app, fullscreen video included, and comes back on top whenever another window takes the front. Turn it off in Settings to have it hide during fullscreen apps again. |
| **Toasts** | Volume level, charger plugged or unplugged, low battery, text copied, color picked. |
| **Expanded** | Media card with artwork, a seekable progress bar and play / pause / next / previous. A **Clipboard** tab with your last 20 copied texts (click one to copy it again), and a **Tools** tab with the magnifiers and color picker. |
| **Magnifier on** | Which magnifier is running and its zoom level. |

## Magnifier

- **Lens** (`Ctrl+Alt+L`): a live 560×360 loupe that follows the cursor while the rest of the screen dims to 45%. It is click-through, so you keep working underneath, and it is hidden from screen capture so it never magnifies itself.
- **Presentation zoom** (`Ctrl+Alt+Z`): freezes the monitor under the cursor and zooms it; move the mouse to pan, scroll to zoom, Esc or right-click to exit. It's a snapshot because a live fullscreen zoom needs UIAccess (a signed app installed in Program Files) to route clicks correctly.
- Zoom steps: 125% → 150% → 200% → 300% → 400% → 500%.

## Shortcuts

| Keys | Action |
|---|---|
| `Ctrl+Alt+L` | Magnifier lens on / off |
| `Ctrl+Alt+Z` | Presentation zoom on / off |
| `Ctrl+Alt+Plus` / `Minus` (or `Up` / `Down`) | Zoom in / out |
| `Ctrl+Alt+M` | Switch between lens and presentation zoom |
| `Ctrl+Alt+0` or `Esc` | Stop magnifying |
| `Ctrl+Alt+X` | Pick a color from anywhere on screen (copies the hex code) |
| `Ctrl+Alt+C` | Open clipboard history |
| `Ctrl+Alt+S` | Settings |
| `Ctrl+Alt+I` | Show or hide the island |
| Scroll on the island | Change volume |
| Right-click the island | Settings |

The tray icon has the same actions, plus **Quit**.

Apps that report to Windows' media controls get the full view: artwork, progress, seeking and play/pause/next. Anything else that plays sound for more than a second (a browser that doesn't report, VLC 3, a game, any player) is still caught through the Windows audio mixer: the island shows the app's icon and the title from its window (e.g. "Lo-fi beats" and "YouTube" from "Lo-fi beats - YouTube - Brave"), and the button brings that window to the front, since such apps can't be paused from outside. For a browser the title is only used when it names a media site, because the window title is whichever tab is in front.

## Privacy

- Clipboard history is kept **in memory only** and is gone when the app exits.
- Text that password managers mark as private (`ExcludeClipboardContentFromMonitorProcessing`) is never recorded.
- Nothing is sent over the network.

Settings are stored in `%APPDATA%\DynamicIsland\settings.json`. Errors are logged to `%LOCALAPPDATA%\DynamicIsland\log.txt`.

## Install

Download `DynamicIsland-Setup-<version>.exe` and run it. Setup:

- installs for your user only (no admin prompt) into `%LOCALAPPDATA%\Programs\Dynamic Island`
- adds a Start menu shortcut, and optionally a desktop shortcut and "start when I sign in"
- downloads and installs the .NET 8 Desktop Runtime from Microsoft if it is missing (that step asks for admin approval, because the runtime is shared by the whole PC)
- upgrades in place: run a newer setup over an older one, even while the app is running

Uninstall from **Settings → Apps → Installed apps**. It asks whether to also remove your settings.

## Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64)

## Building

You need the .NET 8 SDK.

```powershell
dotnet build -c Release
```

To produce a single `DynamicIsland.exe`:

```powershell
dotnet publish -c Release -o publish
```

Or run `build.bat`, which does the same.

To build the installer (needs [Inno Setup 6.5+](https://jrsoftware.org/isinfo.php), e.g. `winget install JRSoftware.InnoSetup`):

```powershell
pwsh installer\build-installer.ps1
```

This writes `dist\DynamicIsland-Setup-<version>.exe`. The version comes from `<Version>` in `DynamicIsland.csproj`.

`DynamicIsland.exe --quit` closes a running copy cleanly; the installer uses it before upgrading or uninstalling.

## Project layout

```
App.xaml(.cs)            Startup, single instance, tray icon, crash logging
UI/IslandWindow          The island: shapes, state machine, toasts, media card, clipboard tab
UI/Spring.cs             Damped spring used for the morph animation
UI/EyedropperOverlay.cs  Frozen-screen color picker with a magnifier loupe
UI/Magnifier.cs          Live lens + dimmer, presentation zoom, zoom steps
UI/SettingsWindow        Settings (each toggle saves immediately)
Services/MediaService    Windows "now playing" session (GlobalSystemMediaTransportControls)
Services/VolumeService   Master volume via Core Audio; follows default-device changes
Services/BatteryService  Charger and battery level events
Services/ClipboardWatcher Clipboard listener and in-memory history
Interop/                 Win32 and Core Audio declarations
installer/               Inno Setup script and build-installer.ps1
tools/make-icon.ps1      Regenerates Assets/island.ico
```

## License

MIT © 2026 Febin
