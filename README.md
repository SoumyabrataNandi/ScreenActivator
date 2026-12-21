# Screen Activator

A small Windows tray app that keeps your PC awake. While it's on, the screen won't turn off or lock, and Microsoft Teams won't switch you to **Away**.

<p align="center">
  <img src="docs/screenshot.png" alt="Screen Activator window: a large green power button, an 'Active for' timer, and the idle-interval picker" width="320">
</p>

- **One file.** `ScreenActivator.exe` is about 24 KB. There's nothing to install and no admin rights are needed.
- **Doesn't get in your way.** It only acts after you've been idle for the time you choose, so it never interferes while you're typing or using the mouse.
- **Runs from the tray.** Closing the window keeps it running in the system tray. It can also start with Windows.

---

## Quick start

1. Double-click **`ScreenActivator.exe`**.
2. The power button turns green: you're now kept active.
3. Close the window. The app keeps running from the system tray (the green power icon near the clock).

To stop it, click the power button again, or right-click the tray icon and choose **Pause** or **Exit**.

> If Windows SmartScreen warns about an unrecognized app, click **More info → Run anyway**. The app isn't code-signed, but you can [build it yourself](#build-from-source) from the source in this folder.

## Using the app

| Control | What it does |
|---|---|
| **Power button** | Turns keep-awake on (green) or off (grey). You can also press <kbd>Space</kbd> or <kbd>Enter</kbd> when it's focused. |
| **Active for** | How long it has been keeping you active this session. |
| **Nudges** | How many times it has reset the idle timer for you. |
| **Idle** | How long since your last real keyboard or mouse input. |
| **Nudge after being idle for** | How long you must be idle before it acts: `30 s`, `1 min` (default), `2 min` or `4 min`. Use the <kbd>←</kbd> <kbd>→</kbd> keys to change it. |
| **Start with Windows** | Starts the app automatically when you sign in, hidden in the tray and already on. |

**Tray icon:** a green icon means active and a grey icon means paused. Left-click it to open the window; right-click for **Pause / Activate**, **Open** and **Exit**.

Only one copy can run at a time. If you start it again, it tells you it's already in the tray.

## How it works

Screen Activator does two separate things, because "screen stays on" and "Teams stays Available" are controlled differently:

1. **Keeps the display and system awake.** It calls the Windows API [`SetThreadExecutionState`](https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-setthreadexecutionstate) with `ES_DISPLAY_REQUIRED | ES_SYSTEM_REQUIRED`. This is the same method video players use to stop the monitor from turning off.
2. **Resets the user-idle timer.** Teams, the screen saver and the automatic lock all measure how long it has been since your last input. Once you've been idle for the chosen interval, the app sends one tiny synthetic input with `SendInput`: the mouse moves 1 pixel and straight back, plus a press of **F15**, a key that exists on the keyboard layout but almost no app uses. As far as Windows is concerned you're active again.

Teams marks you **Away** after about **5 minutes** without input. With the default **1 min** interval the idle time never gets anywhere near that.

## Build from source

You don't need Visual Studio or the .NET SDK. Windows already includes the C# compiler from .NET Framework 4.x.

```powershell
cd D:\ScreenActivator
.\build.ps1
```

This produces `ScreenActivator.exe` next to the source file. If PowerShell blocks the script, run it once with:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

### Project layout

```
ScreenActivator/
├── ScreenActivator.cs    # The whole app: WinForms UI, tray, keep-awake engine
├── build.ps1             # Compiles the app with the csc.exe that ships with Windows
├── ScreenActivator.exe   # Built app
└── docs/screenshot.png
```

## Settings and uninstall

Settings are stored per user in the registry. Nothing is written to Program Files or AppData.

| What | Where |
|---|---|
| Selected interval | `HKCU\Software\ScreenActivator` → `IntervalIndex` |
| Start with Windows | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` → `ScreenActivator` |

**To uninstall:**

1. Turn off **Start with Windows** in the app.
2. Right-click the tray icon and choose **Exit**.
3. Delete the folder.

To also remove the saved interval setting, run:

```powershell
Remove-Item HKCU:\Software\ScreenActivator
```

## Limitations

- **It can't unlock the screen.** If the PC is already locked (for example, you pressed <kbd>Win</kbd>+<kbd>L</kbd>), it can't bring you back to active.
- **Remote desktop.** Synthetic input only counts for the session the app is running in. Run it inside the remote session if that's where Teams runs.
- **Teams in a browser** follows the same idle rules and is kept active too. A status you set yourself in Teams (Busy, Do not disturb, or a manual Away) always wins.
- **Company policy.** Some organizations restrict keep-awake tools. Check that using it is acceptable under your company's IT policy.

## Requirements

- Windows 10 or 11
- .NET Framework 4.x, which is included with Windows 10 and 11
