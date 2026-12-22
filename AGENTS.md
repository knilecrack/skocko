# AGENTS.md

This file provides guidance to coding agents when working with code in this repository.

## What this is

Skocko ("skočko", the little jumper) is a UI-less C# port of [sigoden/window-switcher](https://github.com/sigoden/window-switcher): a background process
(no window, no tray icon) that switches between windows of the same app (Alt+`) and jumps to virtual desktops
(modifiers + number). Windows x64 only, published with Native AOT as a single exe. Its `skocko.ini` has the
same format as the original's `window-switcher.ini`, so config compatibility with the original matters.

## Commands

```
dotnet run --project src -- --selftest # the only tests; exit code 0 = pass, else line number in test/SelfTest.cs of the first failed check
dotnet publish src -c Release -o publish # Native AOT build; needs .NET 11 SDK + Visual Studio C++ build tools
```

- There is no test project and no linter. Tests are `Check(...)` lines in `test/SelfTest.cs`, compiled into the exe; add new ones there.
  There is no way to run a single check — the exit code names the first failing line.
- The exe is `WinExe` (no console): nothing is printed, and a shell does not wait for it. To get the exit code
  of the published exe use `(Start-Process publish\skocko.exe --selftest -Wait -PassThru).ExitCode`.
- A running instance holds the hooks and the single-instance mutex. `skocko --exit` stops it;
  launching a second instance only signals the first to reload its config and exits.

- `--selftest` only covers the pure logic. The keyboard hook, the actual switching and desktop switching
  are not covered by anything automated: verify changes to them live, by running the published exe and
  pressing the hotkeys (or injecting them with `SendInput` scan codes from a script and checking
  `GetForegroundWindow` / the `CurrentVirtualDesktop` registry value). Things that get in the way:
  - Stop any running instance first, including the original Rust `window-switcher` (see below). If it runs
    elevated, killing it needs an elevated prompt (the original has no `--exit`).
  - Simulated Alt+Shift can toggle the keyboard layout when several input languages are installed.
  - The terminal the test runs from can take focus back mid-test and make a step look like a failure.

## Relationship to the original

- **Nothing is shared at run time**: skocko has its own config (`%LOCALAPPDATA%\Skocko\skocko.ini`), mutex
  (`SkockoMutex`), events (`SkockoReloadConfigEvent` / `SkockoExitEvent`), Run key value (`Skocko`) and task
  (`Skocko_StartupTask`). So nothing stops the original and skocko from running at the same time, each with
  its own keyboard hook on the same hotkey. Make sure only one of them runs.
- The ini format is the original's, so that a `window-switcher.ini` can be copied over as is. It may then
  contain keys this port ignores on purpose: `trayicon` and the whole `[switch-apps]` section (the Alt+Tab
  icon overlay). Unknown keys must stay silently ignored.
- Deliberate differences, not bugs to "fix":
  - An invalid config at startup is an error box and exit; the original silently falls back to defaults.
  - A successful reload is only logged; there is no tray balloon.
  - The hook posts messages instead of calling `SendMessageTimeout`, so it returns before the work is done.
  - The tray menu became `--exit`, `--config` and `--startup on|off`.

## Architecture

Flat layout in `src/`, one static class per file in namespace `Skocko`, no dependencies beyond the BCL.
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

**Desktop switching** (`Desktop.Switch`): there is no public API to change the virtual desktop. It reads
the desktop GUID list from the registry and then tries two ways, in this order:

1. The shell's own `IVirtualDesktopManagerInternal::SwitchDesktop` (`SwitchThroughShell`). Undocumented:
   Microsoft changes the interface id whenever its layout changes, and only the id of Windows 11 24H2 and
   later is known here (`Native.cs`). Before switching, its answers are checked against the registry. The
   shell does not move the focus, so the top window of the new desktop (or the desktop itself) is
   activated afterwards. Method slots come from <https://github.com/MScholtes/VirtualDesktop>; to support
   a new Windows release, take the new id and slots from there.
2. If that interface isn't there or fails: activate the topmost window on the target desktop, as Windows
   follows the focus. For an empty desktop, create a short-lived invisible window, move it there and
   activate it.

`Desktop.MoveWindow` (modifiers + left/right arrow) takes the active window to the neighbouring desktop
with the same shell interface (`SwitchDesktopAndMoveForegroundView`). It has no fallback: the documented
`MoveWindowToDesktop` only moves windows of the calling process.

The dummy key tap keeps a lone Win/Alt release from opening the start menu or a menu bar.

**Elevation**: windows of elevated processes can't be activated from a non-elevated process, so they are
filtered out unless we are elevated too. `Startup` mirrors this: Run registry key normally, a scheduled task
(`schtasks` + XML) when elevated.

**Errors**: no console. `Program.cs` (top-level statements) and config reload show a message box (`Native.Alert`); a failed reload
keeps the previous config. Logging exists only in Debug builds (`[Conditional("DEBUG")]` on `Log`), and there only if
`[log] path` is set in the ini; in Release the calls and their message strings are compiled out.

## Conventions and constraints

- **Priorities are speed and low memory, not UI.** No WinForms/WPF (neither works with Native AOT) and no
  NuGet packages. The goal is to match the original Rust exe (0.64 MB, 1.8 MB private memory, 3 threads idle); an empty
  Native AOT program is 0.72 MB. Now: 0.81 MB exe, about 3.4 MB private memory, 3 threads idle, which is
  considered good enough: don't trade readability for more. Check the
  published exe size after adding any BCL type: reflection (`Enum.Parse`, `typeof` tricks), `Process`,
  `Registry`, `File`, `Path`, `Thread`, `WaitHandle`, `DateTime.Now`, parsing a `Guid` from text, formatting
  a number into a string, `string.Split` (use `Config.Split`), LINQ, and new generic collection types (`Dictionary`, `HashSet`; `List<T>` is already
  in) each cost several KB to hundreds of KB. Use the Win32 helpers in `Native.cs` instead (`ReadFile`, `WriteFile`, `RegRead`, `Run`,
  `CreateEventW`, ...). `DateTime.Now` is fine in `Log`, which is Debug only.
  `ConcurrentGarbageCollection` is off in the csproj for that reason.
- Target is .NET 11, `win-x64` only (`GetWindowLongPtrW` and the struct layouts assume 64-bit).
- **Native AOT**: no reflection-based interop. P/Invokes are `[LibraryImport]` on the partial class `Native`
  and are linked directly (`DirectPInvoke` in the csproj: a function from a new DLL needs that DLL added
  there, and its `.lib` under `NativeLibrary` if the linker can't find it),
  COM objects are plain `nint` pointers called through their function table by slot (helpers in
  `Native.cs`; `[GeneratedComInterface]` pulls in the reflection stack), and callbacks are `[UnmanagedCallersOnly]` static methods
  passed as function pointers (`&OnKey`) — not delegates. All Win32 declarations live in `Native.cs`.
- An exception escaping an `[UnmanagedCallersOnly]` callback kills the process, so callbacks must not throw.
  `Keyboard.OnKey` should also not allocate: it runs on every key event of the system.
- Win32 constants are inlined as literals with the name in a comment (`13 /* WH_KEYBOARD_LL */`) rather than
  declared as named constants.
- Hotkeys are matched by keyboard **scan code**, not virtual key (table in `Config.cs`).
- Logic that needs no real windows is kept in pure, public static functions (`Hotkey.Parse`, `Config.Parse`,
  `Desktop.Pick`, `WindowList.BrowserKey`, `Foreground.SortByCreation`) so `SelfTest` can cover it.
- `// ponytail:` comments mark deliberate shortcuts with their known ceiling and upgrade path.
- New ini options should be added to the commented default `src/skocko.ini`, which is
  copied next to the exe and used as the template by `--config`.
