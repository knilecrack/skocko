# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

A UI-less C# port of [sigoden/window-switcher](https://github.com/sigoden/window-switcher): a background process
(no window, no tray icon) that switches between windows of the same app (Alt+`) and jumps to virtual desktops
(modifiers + number). Windows x64 only, published with Native AOT as a single exe. It reads the same
`window-switcher.ini` file and format as the original, so config compatibility with the original matters.

## Commands

```
dotnet run -- --selftest             # the only tests; exit code 0 = pass, else line number in SelfTest.cs of the first failed check
dotnet publish -c Release -o publish # Native AOT build; needs .NET 11 SDK + Visual Studio C++ build tools
```

- There is no test project and no linter. Tests are `Check(...)` lines in `SelfTest.cs`; add new ones there.
  There is no way to run a single check — the exit code names the first failing line.
- The exe is `WinExe` (no console): nothing is printed, and a shell does not wait for it. To get the exit code
  of the published exe use `(Start-Process publish\window-switcher.exe --selftest -Wait -PassThru).ExitCode`.
- A running instance holds the hooks and the single-instance mutex. `window-switcher --exit` stops it;
  launching a second instance only signals the first to reload its config and exits.

## Architecture

Flat layout, one static class per file in namespace `WindowSwitcher`, no dependencies beyond the BCL.
The README has a file-by-file table; what follows is how they fit together.

**Single-threaded message loop.** `App.Run` runs a `GetMessageW` loop on the main thread. Everything else
talks to it through `App.Post` (`PostThreadMessageW` with `WM_APP + n` messages), so all state in `App`,
`Keyboard`, `Foreground` and `Desktop` is touched from that one thread and has no locks:

- `Keyboard.OnKey` — the `WH_KEYBOARD_LL` hook, called by Windows on the main thread for every key event in
  the system. Windows silently removes a slow hook, so it must only update fields and post a message
  (`WM_SWITCH_WINDOWS`, `WM_SWITCH_WINDOWS_DONE`, `WM_SWITCH_DESKTOP`); returning 1 swallows the key.
  Never do real work or show a message box there.
- `Foreground.OnForeground` — a WinEvent hook (out-of-context, so also delivered via the message loop) that
  tracks the foreground window for the blacklist and records first-seen order for `creation_order`.
- `App.WatchConfig` — the only other thread. It waits on two named events (reload, exit) and polls the config
  file's mtime every 2s, then posts `WM_RELOAD_CONFIG` or `WM_QUIT`. `Program.cs` sets those events for
  `--exit` and for a second launch.

**Window switching** (`App.SwitchWindows`): `WindowList.List` returns switchable top-level windows grouped by
app key (exe path; Chrome/Edge get `path::profile[::pwa]` from the AppUserModelID; UWP windows are resolved
through the window owned by the `ApplicationFrameHost` frame). Groups are in z-order, so MRU switching keeps
`s_cycle` — the list as it was at the first press — and walks it while the modifier is held; otherwise it
would only toggle between the top two windows. `WM_SWITCH_WINDOWS_DONE` (modifier released) ends the cycle.

**Desktop switching** (`Desktop.Switch`): there is no public API to change the virtual desktop, so it reads
the desktop GUID list from the registry and activates the topmost window on the target desktop (Windows
follows focus). For an empty desktop it creates a short-lived invisible window, moves it there and
activates it. The dummy key tap keeps a lone Win/Alt release from opening the start menu or a menu bar.

**Elevation**: windows of elevated processes can't be activated from a non-elevated process, so they are
filtered out unless we are elevated too. `Startup` mirrors this: Run registry key normally, a scheduled task
(`schtasks` + XML) when elevated.

**Errors**: no console. `Program.Main` and config reload show a message box (`Native.Alert`); a failed reload
keeps the previous config. Logging is a no-op unless `[log] path` is set in the ini.

## Conventions and constraints

- **Native AOT**: no reflection-based interop. P/Invokes are `[LibraryImport]` on the partial class `Native`,
  COM interfaces use `[GeneratedComInterface]`, and callbacks are `[UnmanagedCallersOnly]` static methods
  passed as function pointers (`&OnKey`) — not delegates. All Win32 declarations live in `Native.cs`.
- Win32 constants are inlined as literals with the name in a comment (`13 /* WH_KEYBOARD_LL */`) rather than
  declared as named constants.
- Hotkeys are matched by keyboard **scan code**, not virtual key (table in `Config.cs`).
- Logic that needs no real windows is kept in pure, public static functions (`Hotkey.Parse`, `Config.Parse`,
  `Desktop.Pick`, `WindowList.BrowserKey`, `Foreground.SortByCreation`) so `SelfTest` can cover it.
- `// ponytail:` comments mark deliberate shortcuts with their known ceiling and upgrade path.
- New ini options should be added to the commented default `window-switcher.ini` in the repo root, which is
  copied next to the exe and used as the template by `--config`.
