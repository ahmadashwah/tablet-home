# Tablet Home

A touch-friendly home screen for Windows 11 tablets, inspired by iPadOS.
Built for and tested on a Surface Pro 7.

## What it does

- Full-screen home with large app icons, pages, folders, search and a Dock
- Opens apps with one tap and maximizes them
- Follows the keyboard: detach it for tablet mode, attach it for desktop mode
  (or choose a mode from the tray icon)
- In tablet mode, replaces the Start menu: the Windows key and the taskbar's
  Start button open Tablet Home
- Pull down from the top-right corner for the Windows control panel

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
- `tests.cs`: automated checks
- `plans/`: the development plan and its progress
