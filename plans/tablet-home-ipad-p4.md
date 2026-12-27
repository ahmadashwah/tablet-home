# tablet-home-ipad-p4 — Folders

Phase p4 delivers app folders: drop one app on another to make one, tap to open
it, rename it, and drag apps out again.

## Current state
Current: implementation complete, reviewed, waiting for the operator to try it
Next: none in this phase
Blockers: none
Validation, 2026-12-26, mouse only: `test.ps1` and `build.ps1` returned 0. Made a
folder, added to it from the pages and the Dock, renamed it, started an app from it,
took apps out until it disappeared, and restarted with everything intact. Search
finds an app inside a folder. Two review findings were fixed and retested. Not
tested: finger, touch keyboard, scrolling a folder with more than 12 apps.

## Locked decisions
- Dropping an app on the middle of another app's icon, after hovering 0.4 seconds
  so the target highlights, makes a folder. Dropping between icons still reorders.
- A folder shows small pictures of up to 9 of its apps. Tapping opens a panel over
  the dimmed home screen; tapping outside closes it. Longer folders scroll.
- A new folder is called "Folder". Tapping the name in the open panel renames it.
  An empty name goes back to "Folder".
- Dragging an app out of the open panel puts it back on the pages. A folder with
  no apps left is removed. A folder with one app stays.
- Search finds apps inside folders. Moving a foldered app to the Dock takes it out
  of the folder. An app is in at most one place.
- Saved as `folder=<id>|<name>` and `infolder=<id>|<app id>`, split at the first
  `|`. The id is letters and digits only. The folder's place is the
  `order=folder:<id>` line from p3.
- Folders whose apps are all uninstalled or hidden are not drawn, but stay saved.
- "Sort home screen A to Z" sorts folders and apps together and keeps folders.

## Entry conditions
- p3 is done: dragging, the `Order` helper and `order=` lines exist.
- Backed up to `backup/before-p3-p4/`.

## Work
- Scope trace: DIRECT — folders are named in the request
- `TabletHome.cs` — a pure `Folders` helper: make, add, take out, rename, and which
  apps are left on the pages.
- `TabletHome.cs` — `Settings` reads and writes the two new line types.
- `TabletHome.cs` — `HomeWindow`: a folder tile, the open panel (reuse `overlay`),
  and the hover rule in p3's drag code.
- `TabletHome.cs` — `FindTile` and `Track` accept a folder as well as an `AppEntry`.
- `tests.cs` — folder checks.

## Decisions & findings
- `overlay` already closes when tapped outside and is used by the hold menu, so
  only one of the two can be open at a time.

## Failure modes to anticipate
- An app disappears because its folder record is damaged: an app that points to a
  missing folder is shown on the pages.
- Reordering makes folders by accident: hover time plus the middle of the icon.
- Line breaks in a folder name damage the settings file: remove them on save.
- The dragged app came from the folder being closed: finish the move first, then
  remove the empty folder.

## Test scope
- Seams: `Folders` helper; `Settings` on a temporary file
- Covered: `tests.cs` — moving items in the saved order
- Extend: `tests.cs` — settings save and load; add folder lines
- New: making a folder takes both apps off the pages and keeps the target's place
- New: taking out the last app removes the folder; one app left keeps it
- New: an app pointing to a missing folder is shown
- New: names containing `|`, `=` or a line break load safely
- Retire: none
- Runner: `test.ps1`

## Done criteria
- `test.ps1` and `build.ps1` return 0.
- Driven with the mouse: make a folder, open it, start an app from it, rename it,
  take an app out, and empty it.
- After exit and restart, folder, name and place are the same.
- Search finds an app that is in a folder.
- The operator's own arrangement is put back after the check.
- The master's Done criteria pass on this final build.
- Operator check, not blocking: make a folder with a finger, and confirm the touch
  keyboard appears when renaming with the keyboard detached.
