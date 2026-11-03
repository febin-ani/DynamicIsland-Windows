# Dynamic Island for Windows 🏝️

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?logo=windows)](https://microsoft.com/windows)
[![Language](https://img.shields.io/badge/Language-C%23%20%2F%20.NET-512BD4?logo=csharp)](https://docs.microsoft.com/dotnet/csharp/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Developer](https://img.shields.io/badge/Developer-Febin-brightgreen)](https://github.com/febin-ani)
[![Release](https://img.shields.io/github/v/release/febin-ani/DynamicIsland-Windows?color=blue&logo=github)](https://github.com/febin-ani/DynamicIsland-Windows/releases/latest)

<p align="center">
  <a href="https://github.com/febin-ani/DynamicIsland-Windows/releases/download/v1.0.0/DynamicIsland.exe">
    <img src="https://img.shields.io/badge/Download-DynamicIsland.exe%20(Direct%20Download)-238636?style=for-the-badge&logo=windows&logoColor=white" alt="Download Executable" />
  </a>
</p>

A sleek, feature-packed **Dynamic Island** power utility and presentation toolkit for Windows 10 and 11, crafted with a pure OLED black aesthetic (`#000000`), fluid spring animations, precision optical magnification, an interactive eyedropper, and a clipboard manager.

Developed by **Febin**.

---

## ✨ Features

### 🏝️ 1. macOS-Inspired Dynamic Island
- **Pure OLED `#000000` Black**: Subpixel anti-aliased squircle silhouette with specular glass rim and camera sensor cluster.
- **Smart Auto-Hide & Spring Hover**: Smoothly collapses into a minimalist pill when idle, and expands instantly with spring physics upon mouse hover.
- **Interactive Control Surface**: Full touch/click access to zoom controls, lens loupe, eyedropper, clipboard history, and settings.
- **Per-Monitor High-DPI Aware**: Scales at native physical resolution without blurring or mouse offset on modern 4K/QHD/FHD displays.

### 🔍 2. Ambient 45% Dimmed Spotlight Loupe
- **45% Ambient Background Dimmer**: Entering Lens mode (`Ctrl + Alt + L`) darkens the rest of the desktop to 45% black, locking the audience's visual focus strictly onto the magnified content.
- **560×360 px Precision Loupe**: Centered rectangular optical loupe with 16px continuous rounded corners.
- **High-Contrast Double-Stroke Bezel**: Outer electric cyan neon glow (`#4B8EFF`, 3.0px) paired with an inner titanium white specular rim (`#FFFFFF`, 1.5px) for crisp contrast on any background.
- **Optical Reticle Crosshairs**: Intersecting hairline crosshairs and central precision focal dot tracking the cursor.
- **Zero "Mirror-in-a-Mirror" Recursion**: Integrated DWM capture exclusion prevents recursive self-sampling.
- **Auto Screen-Fitting**: Loupe automatically clamps to monitor boundaries and never clips or gets stuck at screen corners.

### 🔎 3. Fullscreen Presentation Zoom
- **Ultra-Smooth Pan**: Move mouse to fluidly navigate magnified desktops.
- **Direct Stepped Zoom Points**: 100% → 125% → 150% → 200% → 300%.
- **Clean Snapshots**: Captures a crystal-clear desktop buffer for jitter-free presentation.

### 🎨 4. Interactive Eyedropper & Color Loupe
- **9×9 Magnified Pixel Grid**: Follows your cursor with real-time RGB/HEX readout.
- **Visual Cursor Prompt**: Displays `🎯 Click to Pick • Esc to Cancel` directly beside your mouse.
- **Instant HEX Copy**: Copies color code directly to Windows clipboard and displays an animated confirmation toast on the Dynamic Island.

### 📋 5. Clipboard History Drawer
- **Animated Notification Toasts**: Real-time slide-down alert whenever text is copied.
- **Quick-Access History Drawer**: Review previous clippings and restore them with a single click.

### ⚙️ 6. System Preferences & Startup
- **Run at Windows Startup**: Automatically persist to Windows registry (`HKCU\...\Run`).
- **Customizable Toggles**: Enable/disable auto-hide, clipboard toasts, and hotkey shortcuts.

---

## ⌨️ Global Shortcuts

All shortcuts use the conflict-free `Ctrl + Alt + ...` combination:

| Shortcut | Action |
| :--- | :--- |
| **`Ctrl + Alt + L`** | Toggle Ambient 45% Dimmed Spotlight Loupe |
| **`Ctrl + Alt + Z`** | Toggle Fullscreen Presentation Zoom |
| **`Ctrl + Alt + X`** | Launch Interactive Eyedropper Color Picker |
| **`Ctrl + Alt + C`** | Open Clipboard History Drawer |
| **`Ctrl + Alt + S`** | Open Preferences & Startup Settings |
| **`Ctrl + Alt + +`** | Zoom In (100% → 125% → 150% → 200% → 300%) |
| **`Ctrl + Alt + -`** | Zoom Out |
| **`Ctrl + Alt + 0`** | Reset Zoom to 100% Normal |
| **`Esc`** | Exit Active Zoom, Lens, or Eyedropper |

---

## 🚀 Quick Start & Installation

### Option 1: Run Precompiled Binary (Recommended)
1. Download **[DynamicIsland.exe (v1.0.0)](https://github.com/febin-ani/DynamicIsland-Windows/releases/download/v1.0.0/DynamicIsland.exe)**.
2. Double-click to run — **zero installation required**! (You can also find it under [GitHub Releases](https://github.com/febin-ani/DynamicIsland-Windows/releases)).

### Option 2: Build from Source (Zero Dependencies)
You don't need Visual Studio installed. Any standard Windows installation includes Microsoft .NET C# Compiler (`csc.exe`):

```cmd
git clone https://github.com/febin-ani/DynamicIsland-Windows.git
cd DynamicIsland-Windows
build.bat
```

The compiled binary will be generated at `bin\DynamicIsland.exe`.

---

## 🛠️ Architecture & Tech Stack

- **Platform**: Windows 10 / Windows 11 (64-bit & 32-bit compatible)
- **Language**: C# (.NET Framework 4.8 / Win32 GDI+ & DWM interop)
- **Zero Third-Party Dependencies**: Pure Win32 API (`user32.dll`, `gdi32.dll`, `shcore.dll`)
- **Performance**:
  - Pre-allocated GDI bitmaps and cached pens/brushes for **0 GC allocations** in the render loop.
  - Locked **60+ FPS** hardware-composited presentation.
  - Sub-50MB working set memory footprint.

---

## 👤 Author

Developed with care by **[Febin](https://github.com/febin-ani)**.

Contributions, issues, and feature requests are welcome! Feel free to check the [issues page](https://github.com/febin-ani/DynamicIsland-Windows/issues).

---

## 📄 License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.
