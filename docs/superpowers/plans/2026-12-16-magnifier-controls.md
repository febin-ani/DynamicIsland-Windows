# Magnifier Controls Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** While the lens or presentation zoom is on, the island pill shows `[icon] <mode>  [−] <percent> [+] [✕]` so the zoom can be stepped or ended with a click.

**Architecture:** Add a `Magnifier` state to the island's state machine with its own, wider shape. It reuses `ToastPanel` and shows a new `MagnifierControls` strip in place of `ToastValue`. Ordinary toasts still win while their timer runs. Hover-to-expand is off while a magnifier is active.

**Tech Stack:** C# / WPF on .NET 8 (`net8.0-windows10.0.19041.0`), existing `MagnifierController`.

**Spec:** `docs/superpowers/specs/2026-12-16-magnifier-controls-design.md`

## Global Constraints

- No code copied from other projects.
- Commit messages: plain, imperative, **no `Co-Authored-By` or any Claude/AI line**.
- Do not change existing hotkeys, Esc handling or the zoom overlay's right-click exit.
- Zoom steps stay `MagnifierController.Steps` = 125, 150, 200, 300, 400, 500.
- Glyphs (Segoe Fluent Icons): − `E738`, + `E710`, ✕ `E711`.
- The project has no test project. This change is UI wiring plus two one-line predicates, so it is verified by build + the manual checks below. A test project gets added with Spotlight (calculator), where real parsing logic needs it.
- Version stays 3.1.0 here; the bump to 3.2.0 happens when all five 3.2 features are in.

## Review Focus

1. **Toast during magnifier** (e.g. volume change while zoomed): the toast shows in the normal 320-wide pill, then the pill returns to the controls with the current percent. Checked in Task 1, Step 5 (d).
2. **Clicking a control button must not expand the island.** `ButtonBase` marks `MouseLeftButtonUp` handled, so `Island_MouseLeftButtonUp` should not fire. Checked in Task 1, Step 5 (b).
3. **Edge steps:** at 125% − is disabled (clicking does nothing; the Ctrl+Alt+− hotkey still stops, unchanged); at 500% + is disabled. Checked in Task 1, Step 5 (c).
4. **Island hidden by the user (Ctrl+Alt+I) when a magnifier starts:** it already re-shows itself (`OnMagnifierChanged`), so the controls are reachable. Checked in Task 1, Step 5 (e).
5. **Hover while a magnifier is on doesn't expand; leaving it off restores hover-expand.** Checked in Task 1, Step 5 (a) and (f).

---

### Task 1: Magnifier control strip on the island

**Files:**
- Modify: `UI/Magnifier.cs` (`MagnifierController`, near `ZoomIn`/`ZoomOut`)
- Modify: `UI/IslandWindow.xaml` (`ToastPanel`, around lines 181–201)
- Modify: `UI/IslandWindow.xaml.cs` (`Mode` enum line 21, shapes lines 25–27, `Resolve`/`ApplyMode` ~245–273, `Island_MouseEnter` ~330, `ShowMagnifierStatus` ~447)

**Interfaces:**
- Produces (in `MagnifierController`):
  - `public bool CanZoomIn => Percent < Steps[^1];`
  - `public bool CanZoomOut => Percent > Steps[0];`
- Consumes: existing `ZoomIn()`, `ZoomOut()`, `Stop()`, `Percent`, `Mode`, `IsActive`, `Changed`.

- [ ] **Step 1: Add `CanZoomIn` / `CanZoomOut` to `MagnifierController`** as above.

- [ ] **Step 2: XAML: control strip in `ToastPanel`**

  In column 2 of `ToastPanel`, wrap `ToastValue` and a new horizontal `StackPanel x:Name="MagnifierControls"` (default `Visibility="Collapsed"`, `VerticalAlignment="Center"`) in one `Grid`. Contents, in order:
  - `Button x:Name="MagZoomOutButton"` `Content="&#xE738;"` `ToolTip="Zoom out"` `Click="MagZoomOut_Click"`
  - `TextBlock x:Name="MagPercent"`: white, 12.5, SemiBold, centered, `MinWidth="40"`, `TextAlignment="Center"`
  - `Button x:Name="MagZoomInButton"` `Content="&#xE710;"` `ToolTip="Zoom in"` `Click="MagZoomIn_Click"`
  - `Button x:Name="MagStopButton"` `Content="&#xE711;"` `ToolTip="Stop (Esc)"` `Click="MagStop_Click"` `Margin="6,0,0,0"`

  All three buttons use `Style="{StaticResource IconButton}"` with `Width="28" Height="28" FontSize="12"`. Disabled buttons must look dimmed: if `IconButton` has no `IsEnabled=False` trigger, add one to its template setting `Opacity` 0.35.

- [ ] **Step 3: State machine in `IslandWindow.xaml.cs`**

  - `private enum Mode { Idle, Compact, Toast, Magnifier, Expanded }`
  - `private static readonly Shape MagnifierShape = new(380, 40, 20);` (widen if "Presentation zoom" truncates in Step 5)
  - `Resolve()`: `_expanded ? Expanded : _toastActive ? Toast : _magnifier.IsActive ? Magnifier : _nowPlaying != null ? Compact : Idle`.
  - `ApplyMode`: `Mode.Magnifier => MagnifierShape`; `ShowPanel(ToastPanel, mode is Mode.Toast or Mode.Magnifier, shape)`; `MagnifierControls.Visibility` = Visible only for `Mode.Magnifier`, `ToastValue.Visibility` the opposite.
  - New `private void UpdateMagnifierControls()`: sets `MagPercent.Text = $"{_magnifier.Percent}%"`, `MagZoomInButton.IsEnabled = _magnifier.CanZoomIn`, `MagZoomOutButton.IsEnabled = _magnifier.CanZoomOut`.
  - `ShowMagnifierStatus()`: keep icon and title, pass `""` as value, then call `UpdateMagnifierControls()`.
  - `OnMagnifierChanged()`: when active, always call `UpdateMagnifierControls()`; keep calling `ShowMagnifierStatus()` only when `!_toastActive` (so a showing toast isn't overwritten). The toast timer already calls `ShowMagnifierStatus()` before `Resolve()`; keep that.
  - `Island_MouseEnter`: add `&& !_magnifier.IsActive` to the hover-expand condition.
  - Handlers: `MagZoomOut_Click` → `_magnifier.ZoomOut()` (only reachable when `CanZoomOut`); `MagZoomIn_Click` → `_magnifier.ZoomIn()`; `MagStop_Click` → `_magnifier.Stop()`. Each sets `e.Handled = true`.

- [ ] **Step 4: Build**

  Run: `dotnet build -c Debug` (from `DynamicIsland/`)
  Expected: `Build succeeded.` with 0 errors and no new warnings.

- [ ] **Step 5: Manual check** (close any installed copy first: `DynamicIsland.exe --quit`, then run `bin/Debug/.../DynamicIsland.exe`)

  a. Ctrl+Alt+Z: pill widens to show `Presentation zoom  [−] 200% [+] [✕]`, title not truncated. Hovering the pill for 2 s does **not** expand it.
  b. Click + → 300%, view zooms in, island stays collapsed. Click − → 200%.
  c. Click + until 500%: + dims and does nothing. Click − down to 125%: − dims and does nothing.
  d. Change volume while zoomed: volume toast shows at normal width, then the pill returns to the controls showing the current percent.
  e. Ctrl+Alt+I to hide the island, then Ctrl+Alt+L: island reappears with `Magnifier lens` controls; + and − change the lens zoom.
  f. Click ✕: magnifier ends, pill returns to idle/compact; hover-expand works again. Esc and right-click still exit zoom as before.
  g. Click the empty part of the pill (on the title) while zoomed: island expands (existing behavior).

- [ ] **Step 6: Commit**

```bash
git add UI/Magnifier.cs UI/IslandWindow.xaml UI/IslandWindow.xaml.cs
git commit -m "Magnifier controls on the island: zoom out, zoom in, stop"
```
