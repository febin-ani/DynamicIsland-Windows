# Dynamic Island for Windows

A small, fast Dynamic Island for Windows 10 and 11, written in C# / WPF on .NET 8.

It sits at the top of your main screen as a black pill and changes shape with spring physics to show what's going on:

| State | What it shows |
|---|---|
| **Idle** | A small pill. Hover or click it to open. |
| **Now playing** | Album art, track title, and level bars tinted with the cover's color. Works with Spotify, browsers, Media Player, and any app that reports to Windows' media controls. |
| **Toasts** | Volume level, charger plugged or unplugged, low battery, text copied, color picked. |
| **Expanded** | Media card with artwork, a seekable progress bar and play / pause / next / previous. There's also a **Clipboard** tab with your last 20 copied texts (click one to copy it again) and a screen color picker. |

## Shortcuts

| Keys | Action |
|---|---|
| `Ctrl+Alt+C` | Pick a color from anywhere on screen (copies the hex code) |
| `Ctrl+Alt+V` | Open clipboard history |
| `Ctrl+Alt+I` | Show or hide the island |
| Scroll on the island | Change volume |
| Right-click the island | Settings |

The tray icon has the same actions, plus **Quit**.

## Privacy

- Clipboard history is kept **in memory only** and is gone when the app exits.
- Text that password managers mark as private (`ExcludeClipboardContentFromMonitorProcessing`) is never recorded.
- Nothing is sent over the network.

Settings are stored in `%APPDATA%\DynamicIsland\settings.json`. Errors are logged to `%LOCALAPPDATA%\DynamicIsland\log.txt`.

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

## Project layout

```
App.xaml(.cs)            Startup, single instance, tray icon, crash logging
UI/IslandWindow          The island: shapes, state machine, toasts, media card, clipboard tab
UI/Spring.cs             Damped spring used for the morph animation
UI/EyedropperOverlay.cs  Frozen-screen color picker with a magnifier loupe
UI/SettingsWindow        Settings (each toggle saves immediately)
Services/MediaService    Windows "now playing" session (GlobalSystemMediaTransportControls)
Services/VolumeService   Master volume via Core Audio; follows default-device changes
Services/BatteryService  Charger and battery level events
Services/ClipboardWatcher Clipboard listener and in-memory history
Interop/                 Win32 and Core Audio declarations
tools/make-icon.ps1      Regenerates Assets/island.ico
```

## License

MIT © 2026 Febin
