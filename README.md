# Tablet Home

A touch-friendly home screen for Windows 11 tablets, inspired by iPadOS.
Built for and tested on a Surface Pro 7.

## What it does

- Full-screen home with large app icons, pages, folders, search and a Dock
- Hold the wallpaper to edit the home screen: drag apps to move them, tap a badge to hide
  one, take it out of the Dock or open Windows' list to uninstall it, and tap **Done**.
  Search still finds hidden apps
- Shows the apps from Windows' own list. Newly installed ones appear by themselves
- Opens apps with one tap and maximizes them
- The Dock also shows the apps that are open; hold one to pick a window or close it
- A round Home button floats over apps. Turn it off with **Show floating Home button**
  in the tray icon's menu; it stays while the Windows key option is off
- In an app, rest the pointer at the bottom edge and the Dock slides up over it
- On the home screen, two fingers left or right on the trackpad change the page. A mouse
  wheel does too
- The arrow at the top shows all taskbar icons in a row, also the hidden ones. They work like
  on the taskbar: click them, or right-click or hold them for their own menu
- Swipe up from the bottom edge, like on an iPad: a short way shows the Dock over the app, a
  longer way goes home, and with a hold it shows the open apps. Along the edge it switches apps
- Swipe down from the top edge for notifications, or from the right corner for the control panel
- Right-click an icon for its menu, on the home screen and in the Dock, also over an app. It
  has what Windows offers for the app as well, such as Run as administrator, Open file
  location and Create shortcut
- Pinning an app to the taskbar adds it to the Dock, and unpinning it takes it out. The
  Dock holds up to 8 apps; changes in the Dock do not change the taskbar
- Weather, keyboard language, taskbar icons, Quick Settings and notifications are
  one tap away
- Follows the keyboard: detach it for tablet mode, attach it for desktop mode
  (or choose a mode from the tray icon)
- In tablet mode, replaces the Start menu: the Windows key and a swipe up from the
  bottom edge open Tablet Home
- Swipe up and hold for the app switcher: live pictures of the open windows, without
  Windows' desktops. Tap one to open it, swipe it up or tap its cross to close it.
  Holding the round Home button and **Open apps** in the top bar open it too
- Trackpad gestures like on a Mac, in tablet mode: three fingers left or right slide
  between the home screen and the open apps, up shows all windows, down those of the
  current app, and a pinch with thumb and three fingers goes home. Windows' own
  three-finger swipes are off meanwhile (can be turned off from the tray icon)
- Removes the taskbar in tablet mode and brings it back in desktop mode. A second,
  small `TabletHome.exe` process brings it back if the app crashes
- Pull down from the top-right corner for the Windows control panel
- Swipe down on the home screen to search your apps; **Search Windows** in the search
  bar looks for the same words in files, settings and the web
- Raises the display scale to 225% in tablet mode and sets it to 200% in desktop
  mode, on built-in screens that offer both (can be turned off from the tray icon)
- **Check for updates** in the tray icon's menu installs the newest release from this
  GitHub page and restarts the app. Settings stay; the previous version is kept as
  `TabletHome.old.exe`

Ctrl+Esc still opens the original Start menu.

## Build and run

No installs are needed: it uses the C# compiler included in Windows. The trackpad
gestures come from [mac-style-trackpad](https://github.com/ahmadashwah/mac-style-trackpad),
a Git submodule in `trackpad/`. Clone with `--recurse-submodules`, or run
`git submodule update --init` once.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\TabletHome.exe
```

Run the automated checks with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
```

The app keeps its settings and cached icons next to `TabletHome.exe`.

## Release a new version

Raise `AssemblyVersion` at the top of `TabletHome.cs`, push to `main`, then run
`release.ps1`. It needs the GitHub command line program (`gh`), signed in. Other
devices then get that version with **Check for updates**.

## Files

- `TabletHome.cs`: the source code
- `trackpad/`: the trackpad gestures, shared with a small app of their own
- `app.manifest`: lets the app stay sharp when the display scale changes
- `tests.cs`: automated checks
- `release.ps1`: publishes a release
- `plans/`: the development plan and its progress
