# skocko

A C# port of [sigoden/window-switcher](https://github.com/sigoden/window-switcher) with the UI removed.
It runs in the background with no window and no tray icon, and is compiled with Native AOT into a
single 0.8 MB exe that needs no .NET runtime installed.

- **Switch between windows of the same app** with <kbd>Alt</kbd>+<kbd>`</kbd>, like macOS.
  Hold <kbd>Shift</kbd> to go backwards.
- **Jump straight to a virtual desktop** with modifiers + a number key (off by default).
  Pressing the number of the current desktop goes back to the previous one.
- **Take the active window to the next or previous virtual desktop** with modifiers + the left or
  right arrow key (off by default, needs Windows 11 24H2 or later).

Not ported: the <kbd>Alt</kbd>+<kbd>Tab</kbd> app switcher (it is an icon overlay) and the tray icon.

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
