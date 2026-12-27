# tablet-home-ipad-p3 — Arrange icons

Phase p3 delivers icons that can be dragged to any place, across pages and in and
out of the Dock, and that stay there after a restart.

## Current state
Current: implementation complete, reviewed, waiting for the operator to try it
Next: none in this phase
Blockers: none
Validation, 2026-12-26, mouse only: `test.ps1` and `build.ps1` returned 0. Moved icons
within a page, to a second page, and in and out of the Dock; the order survived a
restart; hold and release opens the menu. The ninth Dock app is covered by
`tests.cs` only. Not run: the A to Z tray item. The original layout was restored.

## Locked decisions
- Hold an icon until it lifts, then move: it drags. Hold and release without
  moving: today's menu opens. So the menu now opens on release, not during the hold.
- A swipe that starts before the icon lifts still changes pages.
- Icons flow in order with no empty gaps; the others move aside.
- Holding a dragged icon at the left or right edge for 0.6 seconds changes page.
- The Dock keeps its limit of 8 installed apps. A drop on a full Dock returns the
  icon to where it was. An app is in the Dock or on the pages, never both.
- Saved in `settings.txt` as one `order=<key>` line per item, in order. For an
  app the key is its id. p4 adds folder keys starting with `folder:`.
- With no `order=` lines the pages stay A to Z, as now. The first drag saves the
  full current order. Newly installed apps go at the end.
- Uninstalled and hidden apps keep their place in the file, so they return to it.
- A tray item, "Sort home screen A to Z", removes the saved order.

## Entry conditions
- p1 is done. This phase creates `tests.cs` and `test.ps1`.
- Backed up to `backup/before-p3-p4/`; p3 and p4 were built together.
- `Settings.Save` writes a complete copy before replacing the file. Keep that.

## Work
- Scope trace: DIRECT — dragging, saved order; the A to Z item is SAFETY: icons
  dragged by accident → no way back to the original order except by hand
- `TabletHome.cs` — a pure `Order` helper: combine saved keys with installed apps;
  move a key before another or to the end.
- `TabletHome.cs` — `Settings` reads and writes `order=`.
- `TabletHome.cs` — `HomeWindow.VisibleApps` uses the saved order; search results
  keep their own order.
- `TabletHome.cs` — `HomeWindow.Track`: lifted state, a copy of the icon that
  follows the finger, page change at the edges, drop on pages or Dock.
- `TabletHome.cs` — `HomeWindow.Rebuild` waits while an icon is being dragged.
- `TabletHome.cs` — `BuildTray` gains the A to Z item.
- `tests.cs` — ordering and settings checks.

## Decisions & findings
- `LoadApps` calls `Rebuild` as icons arrive, and `Rebuild` clears every tile. In
  the middle of a drag that would destroy the icon being held.

## Failure modes to anticipate
- The list is rebuilt during a drag: postpone it, then run it after the drop.
- Touch is lost, the screen rotates or tablet mode ends during a drag: cancel, and
  leave the order unchanged.
- Dragging while search is active would save search order: no dragging then.
- An interrupted save loses the arrangement: keep the safe save.

## Test scope
- Seams: `Order` helper; `Settings` on a temporary file
- Covered: none
- Extend: `tests.cs` — settings save and load; add `order=` lines
- New: no saved order gives A to Z
- New: a new app goes to the end; a missing app keeps its place
- New: moving an item forward, backward, and to the end
- New: an existing `settings.txt` without new lines loads unchanged
- Retire: none
- Runner: `test.ps1`

## Done criteria
- `test.ps1` and `build.ps1` return 0.
- Driven with the mouse: move an icon within a page; move one into and out of the
  Dock; a ninth Dock app is refused.
- Page change during a drag is shown if there are two or more pages; otherwise
  this is reported as not tested on this PC.
- After exit and restart, the arrangement is the same.
- Hold and release still opens the menu; a quick tap still opens the app.
- The operator's own arrangement and Dock are put back after the check.
