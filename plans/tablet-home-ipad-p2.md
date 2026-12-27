# tablet-home-ipad-p2 — Swipe-up bar

Phase p2 delivers a thin bar at the bottom of every app: swipe up for home, swipe
up and hold for open apps, tap for a small menu with Split.

## Current state
Current: not started
Next: back up, then add gesture checks to `tests.cs`
Blockers: none to start; the finger check is needed to finish
Validation: none yet

## Locked decisions
- Position: centered at the bottom of the usable screen area, directly above the
  taskbar. Never on the screen edge itself, because Windows uses that swipe.
- Size: about 240 x 22, with a thinner visible line inside. It covers a small
  strip of the app beneath; that is the accepted cost.
- Swipe up 60 or more and release: home. Swipe up 60 or more and keep still for
  0.4 seconds: open apps. Tap: a small menu with Open apps, Split and Quick
  Settings. Anything else: nothing.
- Split sends Win+Z to the app in front, so neither the bar nor its menu may take
  focus.
- The bar shows only in tablet mode, and not on the home screen.
- The floating Home button stays on by default. A tray item, "Show floating Home
  button", turns it off. Saved as `floatButton=True` or `floatButton=False`; a
  missing line means on.

## Entry conditions
- p1 is done and `Controller.Shortcut(byte key)` exists.
- Back up to `backup/before-p2/` first.
- `FloatButton` already shows how to make a window that takes touches without
  taking focus (`0x08000000` style and the `0x21` message). Reuse that approach.
- There must be a way home if the bar fails: do not remove the floating button.

## Work
- Scope trace: DIRECT — bar, menu, tray option
- `TabletHome.cs` — a `SwipeBar` window, and the shared no-focus setup moved out of
  `FloatButton` so both use one copy.
- `TabletHome.cs` — a pure `Gesture` function: distances, still time and whether
  the finger is up → none, tap, home or open apps.
- `TabletHome.cs` — `UpdateButton`, `Apply`, `Exit` and the display-change handler
  also manage the bar. `Poll` moves it when the usable area changes, because the
  taskbar shrinks when the keyboard is detached.
- `TabletHome.cs` — `Settings` and `BuildTray` gain the floating-button option.
- `tests.cs` — gesture and setting checks. The file and `test.ps1` exist since p3.

## Decisions & findings
- `Maximizer` handles each window once, so an app placed by Split is not
  maximized again. A second app opened later still opens full screen first.

## Failure modes to anticipate
- The bar takes focus, so Split acts on the bar: check the front window is the
  same app before and after opening the menu.
- The bar stays behind when the taskbar moves or the screen rotates.
- The bar covers controls at the bottom of an app: keep it small, and dim it when
  it is not being touched.
- A touch is interrupted halfway: reset without going home.
- Bar left visible after switching to desktop mode or exiting.

## Test scope
- Seams: `Gesture` function; `Settings` read and write on a temporary file
- Covered: none
- Extend: none
- New: short upward movement does nothing
- New: a long upward swipe goes home
- New: a long upward swipe held still opens open apps, once
- New: a tap opens the menu, a sideways drag does nothing
- New: the floating-button setting survives save and load, and defaults to on
- Retire: none
- Runner: `test.ps1`

## Done criteria
- `test.ps1` and `build.ps1` return 0.
- With the mouse on the running app: swipe goes home, swipe and hold opens Task
  View, and the menu's Split opens the Windows layout flyout for the same app.
- The bar is just above the taskbar, absent on the home screen, and gone in
  desktop mode and after exit.
- **Operator check, required:** with the keyboard detached, swipe up with a finger
  in two apps and confirm that home opens and the Windows taskbar does not get in
  the way. This cannot be tested without a person. p3 may proceed while waiting.
