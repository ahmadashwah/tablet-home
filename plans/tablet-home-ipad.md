# Tablet Home: more like an iPad

## Status & cold-start
**Approval: APPROVED 2026-12-26**
**Authored at: 2026-12-26, no Git** (`TabletHome.cs`, 52,403 bytes, saved 1:13:02 PM)
Approval hold: p2. On 2026-12-26 the operator asked for folders ("place items inside
each other to create a folder"), which releases p4 and p3, which it needs. They are
built together before p2; `tests.cs` and `test.ps1` move from p2 to p3.
Current: p1, p3 and p4 built and checked with a mouse; no Git, so changed files: `TabletHome.cs`, `tests.cs`, `test.ps1`
Read: `plans/tablet-home-ipad-p2.md`
Next: the operator tries p1, p3 and p4 with a finger; p2 is the only phase left and starts when they ask
Blockers: none for p1. p2 needs the operator to try a finger swipe (see p2).
Added 2026-12-26 on request, outside the phases: control panel at the top right.
`CornerStrip` (invisible strip, 240 wide, 32 high in apps, 40 on the home screen)
opens Quick Settings on a downward pull and passes plain taps through.
`PanelToTop` moves `ControlCenterWindow` up by the empty part of its window region,
in tablet mode only. Checked with mouse and simulated touch on the home screen and in
Calculator; `test.ps1` and `build.ps1` returned 0. The operator confirmed it with a real finger: 13 logged pulls, 12 landing at the very edge (0) and one at 7, so reading touches directly probably fixed it, not the taller strip. Not checked: upright
screen, administrator apps. p2 must keep clear of this strip.
Backups: `backup/before-control-center/`, `backup/before-finger-pull/`.
Added 2026-12-26 on request, outside the phases: Start replacement, tablet mode only.
`WinKeyWatcher` (own thread) turns a lone Win press into home/back; `TakeOver` closes
Start with Esc once its window (StartMenuExperienceHost, uncloaked) has the keyboard.
Ctrl+Esc still opens Start; `winkey=off` or the tray item switches this off. Also a
Power menu and typing to search. Checked with mouse, injected keys and simulated touch;
`test.ps1` and `build.ps1` returned 0. Not run: Sleep, Restart, Shut down, the tray item
itself, a physical Win key, administrator apps. Backup: `backup/before-start/`.
Then, on request: `StartCover` (invisible window over the taskbar's Start button, placed by
`StartButtonFinder` through UI Automation) keeps Start from opening at all; `TakeOver` stays
as the fallback. With no app open, the Win key hides the home screen. Mouse and simulated
touch: Start never appeared in 6 of 6 taps. Backup: `backup/before-start-cover/`.
Added 2026-12-26 on request, outside the phases: display scale 225% in tablet mode, 200%
in desktop mode (`DisplayScale`, an undocumented Windows call, built-in screen only).
`restore-display-scale.flag` puts 200% back after a crash. `app.manifest` makes the app
redraw at each scale; the home screen shrinks by the same factor to keep its layout.
Off switch: tray item, or `scale=off`. Checked with mouse and simulated touch: mode
changes, exit, crash recovery, dragging, Start cover, corner pull. Not run: the tray item
itself, detaching the keyboard, an external screen. Backup: `backup/before-scale/`.
Added 2026-12-26 on request, outside the phases: the home screen repeats what the taskbar
shows. `TaskbarReader` (was `StartButtonFinder`) reads it through UI Automation about once a
second. Dock: kept apps, a divider, then other open apps; a dot marks what is open; "+N" opens
Task View when they do not fit. Hold an app for its windows and Close. Header: weather text,
language button (Win+Space), taskbar icons. `Launch` goes to an open window first. Checked
with mouse and simulated touch. Not run: "+N" on screen (unit check only), pressing the update
icon, upright screen, Windows in another language (tray and weather go by English names).
Not repeated: unread badges and the notification bell. Backup: `backup/before-dock-apps/`.
Then, on request: `PanelToTop` moves the control panel only when this app opened it
(`Expect`); from the taskbar or Win+A it stays at the bottom. Windows' panel cannot fill the
screen: it accepts the size, then shows nothing, so full screen needs a panel of our own.
Also fixed: an auto-hidden taskbar reports nothing unless its inner window is asked
(`BarWindow`); windows shown twice at once at startup (`UpdateButton` now takes turns); the
Home button misplaced when the scale changes during startup (`Settle`, 10 of 10 starts
correct). The taskbar was opened through its own button, not a finger on an auto-hidden
taskbar. Backup: `backup/before-panel-place/`.
Then, on request: the panel slides down from above the screen in 300 ms when this app opens
it (`Above`). Filmed on the home screen and in Calculator: no flash at the bottom. Closing
still uses Windows' own animation. Backup: `backup/before-slide-down/`.
Then, on request: no taskbar in tablet mode (`TaskbarHider`). Hiding its window failed, since
Windows shows it again, so it gets an empty shape; its buttons can still be read. A guard
process restores it after a crash. The Start cover is removed. Tested: swipe up and Win+T at
home and in Calculator, both ways to the control panel, Dock contents, desktop mode, exit,
crash, restart. Windows' own swipe up from the bottom opens Start, which this app turns into
the home screen (3 of 3), so the swipe-up bar (p2) may not be needed. Win+T on a keyboard
still shows window previews. Hidden icons and this app's own menu open from the home screen's
taskbar icons button. Not tested: pressing a single taskbar icon while it is gone, a second
screen, a taskbar set to always show. Backup: `backup/before-no-taskbar/`.
Then, on request: a swipe down selects this app's search bar (`StartSearch`) and shows the
on-screen keyboard when no keyboard is attached (`TouchKeyboard`). "Search Windows" in the bar
opens Windows' search and types the same words there (`SearchWindows`). Tested with simulated
touch, keyboard detached. The first simulated touch of each test run is lost, so tests start
with a spare tap. Not tested: keyboard attached, upright screen. Backup:
`backup/before-swipe-search/`.
2026-12-26, swipe up: the "3 of 3" above was wrong for real use. Start showed for up to a second,
and the takeover gave up after 1.5 s. Now Start has an empty shape in tablet mode (`StartHider`,
renewed each time because Windows resets it), and the takeover lasts while Start is open. Ctrl+Esc
shows Start as before. The taskbar is also made clear, because it could flash when it slid up.
Tried and dropped: a full-screen strip with `DisableTouchWhenFullscreen`. It stopped the gesture
but also the side swipes, and Windows then counts every app as full screen (notifications).
Tested with simulated swipes of 0.1 to 2.5 s at home and in Calculator, side swipes, exit and
crash; not with a finger. Backup: `backup/before-swipe-home/`.
2026-12-26, app switcher (issue 2, asked for by the operator; replaces Task View and the earlier
non-goal "own app switcher"): a layer on the home screen with DWM thumbnails, also for minimized
windows. Swipe and hold: Windows keeps edge touches from every window, so `TouchReader` reads the
touch screen through raw input; a hold counts only when Start was open during the same touch, which
proves it was the bottom edge and makes the screen's rotation irrelevant. It needs the setting
"Windows key and Start open Tablet Home". Timers for holding need Normal priority: lower ones
wait while touch reports stream in. A window still open 1.5 s after it was told to close comes
forward, because it probably asks something. Checked with simulated touch; not with a real
finger or an upright screen.
2026-12-27, edit mode (asked for by the operator): hold an empty place on the pages. Icons wiggle,
move without a hold, and have a badge that asks: hide (from the Dock: back to the pages), or open
Windows' list of installed apps. A link to the
page of one Store app only opened the same list. Ends with Done, a tap on the wallpaper, Esc, search, the app switcher or going home. Checked
with simulated touch in a separate window; not with a real finger.
2026-12-27, Dock follows taskbar pins (asked for by the operator): read from the `Favorites` value of
Explorer's `Taskband` registry key, whose layout is undocumented; an unexpected layout is ignored.
Only changes count from the first look on (`pins=` in the settings). One way: Windows has no
supported way for a program to pin another app. Checked with a copy of the list; not by pinning.
2026-12-27, hidden taskbar icons open below their button: Windows' own panel, which it opens at
the taskbar each time, gets an empty shape first and then rolls down below the button. The shape is
put back when it is done, after 3 s, on exit, and by the guard after a crash.
2026-12-27, updates (asked for by the operator): "Check for updates" above Exit in the tray menu.
Takes `TabletHome.exe` from the latest GitHub release, only from this repository, and checks its
SHA-256 as reported by GitHub and its version. The running program is renamed, the new one starts
with `/after <pid>`. Rehearsed with a local server: damaged file, good update, no connection.
2026-12-29, Mac-style trackpad (asked for by the operator), tablet mode only: `TouchReader` also reads
the trackpad through raw input, `PadGesture` tells the gestures apart, `SpaceSlider` slides DWM
thumbnails of the home screen and the open windows, in the order they were opened. Minimized
windows are left out. Windows' own three-finger swipes are off meanwhile. The running shell ignores
changes in the registry (`ThreeFingerSlideEnabled`) and broadcasts, so `PadSetting` calls the
undocumented `GetSetting` in `SettingsHandlers_nt.dll`, which the Settings app uses; that works at
once. It runs in a short second copy (`TabletHome.exe /trackpad off|on`). The choice to go back to is
kept in `%LOCALAPPDATA%\MacStyleTrackpad`. Tested with a simulated trackpad (`CreateSyntheticPointerDevice2`,
type 5): slides, up, down, pinch, desktop mode and back.
2026-12-29, the trackpad code moved to its own repository, `mac-style-trackpad`, with a small app
(asked for by the operator). It is a submodule in `trackpad/`; `trackpad/Trackpad.cs` is compiled
in. `PadOwner` lets Tablet Home go first when both run.
2026-12-29, Dock over apps (asked for by the operator), tablet mode only: `SlideDock` comes up after
the pointer rested 250 ms at the bottom edge and goes 350 ms after it left. It never takes the focus,
and stays away while a finger is used, because Windows then hides the pointer. A short swipe up for
the same Dock is still to do. Checked with a simulated pointer.
2026-12-29, the floating Home button is optional (`homebutton=off`), on by default. It shows anyway
while "Windows key and Start open Tablet Home" is off, because a swipe up opens Start then.
2026-12-29, installed and removed apps show by themselves: `AppWatch` watches both Start menu folders
and `%LOCALAPPDATA%\Packages`, and has the list read again 3 and 15 s after the last change.
2026-12-30, right click opens the icon menu (asked for by the operator), where a finger holds. Both
menus come from `Controller.MenuFor`. In `SlideDock` it is a popup above the icon that keeps the Dock
up until something is chosen or clicked elsewhere.
2026-12-30, two fingers sideways on the trackpad change the page, up and down no longer do (asked for
by the operator). `PagePad` reads the trackpad itself, also with the Mac gestures off, because wheel
messages go on after the fingers lift and look the same as those of a mouse wheel, which still works.
2026-12-30, the arrow rolls down one list of all taskbar icons, hidden ones included (asked for by the
operator). Windows' panel of hidden icons can be read and pressed while it is closed. Its own panel only
opens from the list when it cannot be read yet. Checked with a simulated mouse; not on a second device.
2026-12-30, swipes from the bottom edge like on an iPad (asked for by the operator): `EdgeSwipe`, fed by
`TouchReader`. Windows opens Start after 2 to 3 percent of the height, whatever comes next, so over an app
Start waits (`WaitForSwipe`) until the finger lifts: below 18 percent it is closed again (`CloseQuietly`)
and the Dock shows; above, it is the home screen as before. A second short swipe goes home. Along the edge
Windows does nothing, and `SpaceSlider` moves with the finger, also with the Mac gestures off. At home a
swipe up shows the first page. On an upright screen all of this stays as it was, because the touch screen
reports its own directions. Checked with simulated touch; the first try with a real finger failed: a
Surface reports fingers in hundredths of a millimetre through a device that was taken for a program's,
in pixels, so every touch counted as the bottom edge. Now the range of the device is used for all.
2026-12-30, after a recording of the operator's finger: swipe and hold missed 4 of 7 real holds, because a
finger creeps on while it rests. `HoldWatch` now allows 2.5 percent of the height in 200 ms; the recorded
swipes are checks in `tests.cs`. A pull from the top edge opens the notifications (asked for by the
operator), from the right corner the control panel. Touches did not reach the edge windows any more, so
`TopPull` reads the touch screen; the windows still keep the touch from the app below.
2026-12-31, the icon menu also has Windows' own entries (asked for by the operator): `ShellMenu` asks for
them each time, 30 to 400 ms, and matches their English names. The pins for Start and the taskbar are left
out, and Uninstall opens Windows' list, so that one tap cannot remove an app.
2026-12-31, the arrow shows the taskbar icons as a row of large pictures instead of a list of names (asked
for by the operator). `TrayPictures` finds them by name: the icon of an installed app, else the picture
Windows keeps in `NotifyIconSettings`, else a letter. A badge an app draws on its icon is not shown.
2026-12-31, the icons in that row work as on the taskbar (asked for by the operator): a click presses them, a
right click or a hold opens their own menu. `IconMenu` calls `ShowContextMenu` of UI Automation, which works
while Windows hides the icon, and `MenuDrop` moves menus that open at the bottom of the screen to the icon.
Validation: checks passed for p1, p3 and p4 (see their shards); finger use not tested
Audit: self-audit by the author, 1 round, closed; findings repaired in place. No
independent auditor was used.

## Goal
With the keyboard detached, Tablet Home feels close to an iPad: Windows' own
panels act as Control Center, Notification Center, app switcher and search; a
swipe up goes home from any app; icons can be arranged and grouped in folders.

## Scope contract
- **Requested outcome:** an iPad-like experience that integrates with existing
  Windows components instead of rebuilding them.
- **Named semantic boundary:** the Tablet Home launcher (`TabletHome.cs`) while
  tablet mode is active.
- **Explicit inclusions:** Quick Settings, notifications, Task View, snap
  layouts, widgets and Windows Search opened from Tablet Home; swipe-up bar;
  drag to arrange; folders; the Dock menu bug.
- **Explicit exclusions:** none stated by the operator.
- **Intent class:** bounded outcome

## Non-goals
- Replacing or restyling the Windows panels. Windows does not allow it.
- Replacing the Windows shell or taskbar, or changing Windows settings beyond
  the single-tap setting Tablet Home already manages and restores.
- Any change to how desktop mode behaves.
- Folders in the Dock, folders inside folders.

## Phase map
**Phase p1 — Windows panels work from the home screen, and the two bugs are fixed**
- Enters when: start here, after approval
- Done signal: Done criteria in the p1 shard
- If it fails: restore the p1 backup, stop and report
- Shard: `plans/tablet-home-ipad-p1.md`

**Phase p2 — Swipe up goes home from any app; Split and open apps are one tap away**
- Enters when: p1 is done (uses its shortcut sender)
- Done signal: Done criteria in the p2 shard
- If it fails: turn the bar off; the floating Home button still works
- Shard: `plans/tablet-home-ipad-p2.md`

**Phase p3 — Icons can be dragged into any order, and in and out of the Dock**
- Enters when: p1 is done. Creates `tests.cs` and `test.ps1`.
- Done signal: Done criteria in the p3 shard
- If it fails: restore the p3 backup; without saved order the list stays A to Z
- Shard: `plans/tablet-home-ipad-p3.md`

**Phase p4 — Dropping one app on another makes a folder**
- Enters when: p3 is done (uses its drag and saved order)
- Done signal: Done criteria in the p4 shard
- If it fails: restore the p4 backup; arranging still works
- Shard: `plans/tablet-home-ipad-p4.md`

## Files touched
- `TabletHome.cs` — P1, P2, P3, P4 — all app source; phases run one at a time
- `tests.cs` — P3 (created), P4, P2 — checks for the pure logic
- `test.ps1` — P3 — builds and runs `tests.cs`
- `settings.txt` — P2, P3, P4 — new lines written by the app itself
- `backup/` — P1, P2, P3, P4 — copy of source, exe and settings before each phase

## Background findings
Checked on this PC on 2026-12-26 by opening each panel and reading which window
came to the front:

| Route | Result |
|---|---|
| Win+A | Quick Settings (`ControlCenterWindow`) — works |
| Win+N | Notification Center — works |
| Win+S | Windows Search — works |
| Win+W | Widgets (`WindowsDashboard`) — works |
| Win+Tab | Task View — works |
| Win+Z | opens a small flyout at the top right of the app in front — taken to be snap layouts; its contents were not inspected |
| `ms-actioncenter:controlcenter/...` link | wrong: opens File Explorer |
| `shell:::{3080F90E-...}` | wrong: shows an Explorer error box |

- The first five were repeated with the full-screen home screen in front. All
  opened on top of it. After Esc the home screen was in front again, except
  after Task View.
- The last row is the exact command `Controller.TaskView` uses, so the "Open
  apps" button and holding the floating button are broken today.
- `HomeWindow.ShowMenu`: a `//` comment swallows the "Add to Dock" row. The next
  `if` then becomes the body of the `else if`, so docked apps lose the
  Hide/Show row as well.
- The screen reports 1368 x 912 to a program that ignores display scaling. The
  taskbar takes the bottom 48.
- The tablet taskbar setting (`ExpandableTaskbar`) is on. With the keyboard
  detached the taskbar shrinks, and swiping up from the very edge belongs to
  Windows. The swipe bar must therefore sit above that edge.
- The keyboard was attached during all of these checks.

## Done criteria
- In tablet mode, all of these work in one sitting on the final build: open each
  Windows panel, go home by swiping, rearrange icons, make a folder, restart
  Tablet Home and find the arrangement intact.
- Switching to desktop mode hides everything Tablet Home adds and restores
  window sizes, as it does today.
- No new entry in `error.log` during that run.

## Parking lot
- Esc does not close the hold menu on the home screen; existed before p1. Tapping
  outside works.
- Dock that slides over apps, with recent apps — useful, separate from the above.
- Open and close animations that grow from the icon — finishing touch.
- App Library page with automatic groups — finishing touch.
- Own widgets on the home screen — replaced for now by the Windows panel.
- Own app switcher with live previews and flick-to-close — replaced by Task View.
