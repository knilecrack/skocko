# skocko

A C# port of [sigoden/window-switcher](https://github.com/sigoden/window-switcher) with the UI removed.
It runs in the background with no window and no tray icon, and is compiled with Native AOT into a
single 0.8 MB exe that needs no .NET runtime installed.

## What it does

### Switch between windows of the same app

<kbd>Alt</kbd>+<kbd>`</kbd>, like macOS. Keep <kbd>Alt</kbd> held and tap <kbd>`</kbd> to go through all of them.
Hold <kbd>Shift</kbd> to go backwards.

![Alt+backtick cycling through three windows of the same app](docs/gifs/windows.gif)

### Jump straight to a virtual desktop

Modifiers + a number key. Pressing the number of the current desktop goes back to the previous one.
Off by default, see [Turn on the desktop hotkeys](#turn-on-the-desktop-hotkeys).

![Jumping from desktop 1 to 3 and back with a number key](docs/gifs/desktops.gif)

### Take the active window with you

Modifiers + the left or right arrow key move the active window to the previous or next virtual desktop,
and go there with it. Off by default, needs Windows 11 24H2 or later.

![Carrying a window to the next virtual desktop](docs/gifs/move-window.gif)

Not ported: the <kbd>Alt</kbd>+<kbd>Tab</kbd> app switcher (it is an icon overlay) and the tray icon.

## Requirements

- 64-bit (x64) Windows 10 or 11. It is developed and tested on Windows 11 only.
- Nothing else to run it: no .NET runtime, no installer, no administrator rights.
- Moving a window to another desktop needs Windows 11 24H2 or later. Jumping to a desktop works on
  older versions too, in a slower way.

## Install

In PowerShell:

```
irm https://raw.githubusercontent.com/knilecrack/skocko/main/install.ps1 | iex
```

This downloads `skocko.exe` and a default `skocko.ini` from the
[latest release](https://github.com/knilecrack/skocko/releases/latest) into `%LOCALAPPDATA%\Skocko`,
registers it to start at logon and starts it. Run it again to update; your `skocko.ini` is kept.
Or download the two files yourself and put them anywhere.

The exe is not signed, and it watches the keyboard to see its hotkeys, so an antivirus may ask about it.

To remove it:

```
Start-Process "$env:LOCALAPPDATA\Skocko\skocko.exe" '--startup','off' -Wait
Start-Process "$env:LOCALAPPDATA\Skocko\skocko.exe" '--exit' -Wait
Remove-Item "$env:LOCALAPPDATA\Skocko" -Recurse
```

## Build

Needs the .NET 11 SDK and the Visual Studio C++ build tools (for the Native AOT linker). Windows x64 only.

```
dotnet publish src -c Release -o publish
```

## Use

```
skocko                    run in the background
skocko --exit             stop the running instance
skocko --config           open the config file in Notepad
skocko --startup on|off   start at logon
skocko --selftest         exit code 0 if the built-in checks pass
```

Starting it a second time reloads the config of the running instance instead.

Windows of apps running as administrator can only be switched if skocko runs as
administrator too. `--startup on` from an elevated prompt registers a scheduled task that starts
it elevated at logon.

## Configure

The config file is `%LOCALAPPDATA%\Skocko\skocko.ini`. If that folder doesn't exist, a `skocko.ini`
next to the exe is used. See [skocko.ini](src/skocko.ini) for all options. The format is the one the
original uses, so its `window-switcher.ini` can be copied over as is.

Changes are picked up automatically within a couple of seconds. An invalid value shows an error
box, and the previous settings stay in effect.

There is no console, so errors are shown in a message box. Release builds write no log; in a
Debug build, set `path` in the `[log]` section to write a log file.

### Turn on the desktop hotkeys

Run `skocko --config`, or open `%LOCALAPPDATA%\Skocko\skocko.ini`, and set these under `[switch-desktops]`:

```ini
[switch-desktops]
enable = yes
modifiers = win+ctrl+shift
move_window_modifiers = win+ctrl+shift
```

| Keys | Action |
|---|---|
| <kbd>Win</kbd>+<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>1</kbd> to <kbd>9</kbd> | Go to that desktop, or back if already there |
| <kbd>Win</kbd>+<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>←</kbd> / <kbd>→</kbd> | Take the active window to the previous / next desktop |

## Code

Everything is in `src/`, except the checks in `test/`.

| File | What it does |
|---|---|
| `Program.cs` | Command line, single instance |
| `App.cs` | Message loop, window switching logic, config reload |
| `Keyboard.cs` | Low-level keyboard hook |
| `WindowList.cs` | Which windows can be switched to, grouped by app |
| `Foreground.cs` | Blacklist and window creation order |
| `Desktop.cs` | Virtual desktop switching |
| `Config.cs` | Ini file and hotkey parsing |
| `Startup.cs` | Start at logon |
| `Native.cs` | Win32 declarations |
| `test/SelfTest.cs` | Checks behind `--selftest` |

## License

MIT, like the original. See [LICENSE](LICENSE).

