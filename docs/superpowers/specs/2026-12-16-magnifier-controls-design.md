# Magnifier controls on the island (3.2)

Status: approved 2026-12-16. Size: small change. First of five 3.2 features
(order: magnifier controls, gestures, file shelf, Spotlight search, lyrics).

## Why

The lens and presentation zoom can only be adjusted or left from the keyboard
(Ctrl+Alt+− / +, Esc, right-click). Users want simple, visible controls to step
the zoom and to get out of it.

## Goals

- While a magnifier is on, the island's status pill shows
  `[icon] <mode name>  [−]  <percent>  [+]  [✕]`.
- − / + step through `MagnifierController.Steps` (125–500%), same as the hotkeys.
  Each dims (disabled) at the lowest / highest step.
- ✕ stops the magnifier, same as Esc.
- Works in both Lens and Presentation zoom modes.

## Non-goals

- No new floating toolbar or window.
- No change to existing hotkeys, Esc or right-click exit.
- No mode-switch button (Ctrl+Alt+M stays keyboard-only).

## Anti-goals

- Controls that cover presentation content.
- The island expanding on hover while you reach for the buttons.

## Behaviour details

- Hover-to-expand is suppressed while a magnifier is active. Clicking the pill
  outside the buttons still expands the island.
- A toast (volume, clipboard, battery…) still takes the pill for its normal
  duration; afterwards the magnifier controls return (as the status does today).
- Clicks on the buttons must not bubble to the island's click-to-expand handler.

## Approaches considered

1. **Buttons inside the existing magnifier status pill** (chosen). Reuses the
   Toast mode the island already enters while a magnifier is on; nothing new on
   screen; the island is already re-asserted above the magnifier overlays.
2. Floating toolbar near the cursor or screen edge (like Windows Magnifier):
   covers presentation content, another window to manage. Rejected.
3. Tray-menu items only: invisible during use. Rejected.

## Left to the builder

- Exact pill width for the magnifier state (currently `ToastShape` 320×40);
  widen only as needed, possibly a dedicated shape for this state.
- Button styling: reuse the existing `IconButton` style scaled down, or a small
  variant, with Segoe Fluent glyphs (− E738, + E710, ✕ E711).
- How the controls row is hidden for ordinary toasts (e.g. a separate element
  shown only for magnifier status).
