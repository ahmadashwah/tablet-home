# Tablet Home

A touch-friendly home screen for Windows 11 tablets, inspired by iPadOS.
Built for and tested on a Surface Pro 7.

## What it does

- Full-screen home with large app icons, pages, folders, search and a Dock
- Opens apps with one tap and maximizes them
- The Dock also shows the apps that are open; hold one to pick a window or close it
- Weather, keyboard language, taskbar icons, Quick Settings and notifications are
  one tap away
- Follows the keyboard: detach it for tablet mode, attach it for desktop mode
  (or choose a mode from the tray icon)
- In tablet mode, replaces the Start menu: the Windows key and a swipe up from the
  bottom edge open Tablet Home
- Swipe up and hold for the app switcher: live pictures of the open windows, without
  Windows' desktops. Tap one to open it, swipe it up or tap its cross to close it.
  Holding the round Home button and **Open apps** in the top bar open it too
- Removes the taskbar in tablet mode and brings it back in desktop mode. A second,
  small `TabletHome.exe` process brings it back if the app crashes
- Pull down from the top-right corner for the Windows control panel
- Swipe down on the home screen to search your apps; **Search Windows** in the search
  bar looks for the same words in files, settings and the web
- Raises the display scale to 225% in tablet mode and sets it to 200% in desktop
  mode, on built-in screens that offer both (can be turned off from the tray icon)

Ctrl+Esc still opens the original Start menu.

## Build and run

No installs are needed: it uses the C# compiler included in Windows.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\TabletHome.exe
```

Run the automated checks with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
```

The app keeps its settings and cached icons next to `TabletHome.exe`.

## Files

- `TabletHome.cs`: all the source code
- `app.manifest`: lets the app stay sharp when the display scale changes
- `tests.cs`: automated checks
- `plans/`: the development plan and its progress
