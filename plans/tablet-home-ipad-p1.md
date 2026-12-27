# tablet-home-ipad-p1 — Windows panels and bug fixes

Phase p1 delivers a home screen whose clock, battery area and buttons open the
matching Windows panels, with working "Open apps" and "Add to Dock".

## Current state
Current: implementation complete, reviewed, waiting for the operator to try it
Next: none in this phase
Blockers: none
Validation, 2026-12-26, mouse only: build returned 0. Quick Settings, clock,
Widgets, pull down and Open apps each brought the expected window class forward
with no Home button showing. A short pull and a sideways drag opened nothing.
Both hold menus show their Dock and Hide rows. Calculator was added to the Dock
and removed; `settings.txt` ended identical to the backup. Holding the floating
button opens Task View. No `error.log`. Not tested: finger, upright screen,
administrator apps in front. After review, curved sideways swipes were fixed and
page changes passed with a temporary second page; settings were restored.

## Locked decisions
- Panels are opened by sending the Windows shortcut (Win+A, N, S, W, Tab), not
  by links or shell commands. Reason: the tested alternatives opened the wrong
  thing (master, Background findings).
- One method sends every shortcut. Later phases reuse it: `Controller.Shortcut(byte key)`.
- Mapping: battery area → Quick Settings; clock and date → Notification Center;
  "Open apps" → Task View; new Widgets button → Widgets; pull down on the app
  pages → Windows Search. The existing app search box stays.

## Entry conditions
- The master is approved.
- The code must compile with the C# 5 compiler in `build.ps1`.
- Before editing, copy `TabletHome.cs`, `TabletHome.exe` and `settings.txt` to
  `backup/before-p1/`. There is no Git to go back to.

## Work
- Scope trace: DIRECT — panels, pull-down search and both bug fixes. The Home
  button change is SAFETY: home screen → open a panel → the front window is no
  longer Tablet Home, so `UpdateButton` shows a Home button over the home screen.
- `TabletHome.cs` — add `Controller.Shortcut`, using `SendInput` to press and
  release Win plus the key as one batch.
- `TabletHome.cs` — `Controller.TaskView` uses it in place of the broken command.
- `TabletHome.cs` — `HomeWindow.Build`: tap actions on the clock and battery
  area, each at least 48 high; a Widgets round button; accessible names. If
  there is no battery reading, show a settings symbol so the area can be tapped.
- `TabletHome.cs` — `HomeWindow.Track`: a mostly vertical downward drag of 90 or
  more on the page area opens Windows Search and does not move the pages.
- `TabletHome.cs` — `HomeWindow.ShowMenu`: move the comment off the code line so
  "Add to Dock" and the Hide/Show row return.
- `TabletHome.cs` — `Controller.UpdateButton`: keep the Home button hidden while a
  Windows panel opened from the home screen is in front.

## Decisions & findings
- After closing Task View with Esc, the last used app comes forward, not the home
  screen, because Windows leaves Tablet Home out of its app list. The Home button
  shows, so there is a way back. Cancelling cannot easily be told apart from
  choosing that same app.
- Quick Settings always shows its symbol, with the battery level beside it.

## Failure modes to anticipate
- Win key left pressed if sending fails halfway: send press and release in one
  batch, and check the returned count.
- A swipe sideways with a little downward movement opens search: a drag that began
  downward becomes sideways as soon as the sideways distance is the larger one.
- Dismissing Task View leaves the operator without a way home: the home screen or
  the Home button must be visible afterwards.
- An app running as administrator in front may ignore sent shortcuts. This is a
  known Windows limit; the home screen itself is not affected.

## Test scope
- Seams: running app, observed by the front window's class and by accessible names
- Covered: none
- Extend: none
- New: none automated. This phase is wiring to Windows; the checks below drive
  the running app.
- Retire: none
- Runner: `build.ps1`, then a scripted drive of the running app

## Done criteria
- `build.ps1` returns 0.
- Clicking each of the five controls brings the expected window class to the
  front, on top of the home screen. Esc closes it.
- A sideways drag still changes pages, or springs back with one page.
- Holding an app that is not in the Dock shows "Add to Dock" and "Hide from home
  screen"; an app in the Dock shows "Remove from Dock" and the Hide row. Adding
  then removing one app leaves the `dock=` lines as they were.
- No Home button appears over the home screen while a panel is open.
- Operator check, not blocking: the same taps with a finger.
