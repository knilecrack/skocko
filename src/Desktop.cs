using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Skocko.Native;

namespace Skocko;

static unsafe class Desktop
{
    public const uint ModWin = 1, ModCtrl = 2, ModShift = 4, ModAlt = 8;

    /// <summary>
    /// The desktop that the last switch left.
    /// </summary>
    static Guid? s_previous;
    static nint s_manager; // IVirtualDesktopManager
    static nint s_shell; // IVirtualDesktopManagerInternal

    /// <summary>
    /// Parses e.g. "win+ctrl+shift" into a set of Mod* flags.
    /// </summary>
    public static uint? ParseModifiers(string value)
    {
        uint mods = 0;
        foreach (string key in Config.Split(value, '+'))
        {
            switch (key.ToLowerInvariant())
            {
                case "win": mods |= ModWin; break;
                case "ctrl": mods |= ModCtrl; break;
                case "shift": mods |= ModShift; break;
                case "alt": mods |= ModAlt; break;
                default: return null;
            }
        }
        return mods;
    }

    /// <summary>
    /// The modifier keys currently held, as Mod* flags.
    /// </summary>
    public static uint PressedModifiers()
    {
        uint mods = 0;
        if (IsPressed(0x5b) || IsPressed(0x5c))
        {
            mods |= ModWin; // VK_LWIN, VK_RWIN
        }

        if (IsPressed(0x11))
        {
            mods |= ModCtrl; // VK_CONTROL
        }

        if (IsPressed(0x10))
        {
            mods |= ModShift; // VK_SHIFT
        }

        if (IsPressed(0x12))
        {
            mods |= ModAlt; // VK_MENU
        }

        return mods;
    }

    static bool IsPressed(int virtualKey) => GetAsyncKeyState(virtualKey) < 0;

    /// <summary>
    /// Goes to the virtual desktop at `target` (zero-based), or back to the previous one if
    /// already there. Does nothing if there is no such desktop.
    ///
    /// Windows has no public API for this, but it follows the focus: activating a window brings
    /// up its desktop in one go, unlike Win+Ctrl+Left/Right which takes about a second per desktop.
    /// </summary>
    public static void Switch(int target, bool isAdmin)
    {
        TapDummyKey();

        var (desktops, current) = ReadDesktops();
        if (Pick(desktops, current, s_previous, target) is not Guid desktop)
        {
            return;
        }

        nint manager = Manager();
        nint window = TopWindow(manager, desktop, isAdmin);
        if (SwitchThroughShell(desktop, desktops.Length, withWindow: false))
        {
            // The shell changes the desktop but not the focus, which would stay on a window that
            // is no longer visible. Give it to the top window here, or to the desktop itself.
            WindowList.SetForeground(window != 0 ? window : GetShellWindow());
        }
        else if (window != 0)
        {
            // Windows follows the focus: activating a window brings up its desktop
            WindowList.SetForeground(window);
        }
        else
        {
            ActivateEmptyDesktop(manager, desktop);
        }

        s_previous = current;
    }

    /// <summary>
    /// Moves the active window to the desktop before (-1) or after (1) the current one, and goes
    /// there with it. Does nothing at either end of the row of desktops.
    ///
    /// Only the shell can move a window of another app, so unlike Switch this has no fallback:
    /// on a Windows whose shell interface we don't know, nothing happens.
    /// </summary>
    public static void MoveWindow(int direction)
    {
        TapDummyKey();

        var (desktops, current) = ReadDesktops();
        int target = Array.IndexOf(desktops, current) + direction;
        if (target < 0 || target >= desktops.Length)
        {
            return;
        }

        if (SwitchThroughShell(desktops[target], desktops.Length, withWindow: true))
        {
            s_previous = current;
        }
    }

    /// <summary>
    /// The shell's virtual desktop manager, 0 if this Windows doesn't have the version we know.
    /// </summary>
    static nint Shell()
    {
        if (s_shell == 0
            && CoCreateInstance(CLSID_ImmersiveShell, 0, 4 /* CLSCTX_LOCAL_SERVER */, IID_IServiceProvider, out nint provider) >= 0
            && provider != 0)
        {
            QueryService(provider, SID_VirtualDesktopManagerInternal, IID_IVirtualDesktopManagerInternal, out s_shell);
            Release(provider);
        }
        return s_shell;
    }

    /// <summary>
    /// Asks the shell to show a desktop. False if it can't, in which case nothing has changed
    /// and the caller falls back to activating a window.
    ///
    /// The interface is not documented, so its answers are checked against what we know before
    /// the switch: the number of desktops, and the id of the desktop it found.
    /// </summary>
    static bool SwitchThroughShell(Guid desktop, int desktopCount, bool withWindow)
    {
        nint shell = Shell();
        if (shell == 0)
        {
            return false;
        }

        bool switched = false;
        if (GetDesktopCount(shell, out int count) >= 0 && count == desktopCount
            && FindDesktop(shell, desktop, out nint target) >= 0 && target != 0)
        {
            switched = GetDesktopId(target, out Guid id) >= 0 && id == desktop && SwitchDesktop(shell, target, withWindow) >= 0;
            Release(target);
        }
        if (!switched)
        {
            // Explorer may have restarted, which leaves us with a dead object. Get a new one next time.
            Release(shell);
            s_shell = 0;
        }
        return switched;
    }

    /// <summary>
    /// Whether the shell's interface is there and agrees with the registry, without switching.
    /// Null if this Windows doesn't have the version we know.
    /// </summary>
    public static bool? ShellAgrees()
    {
        nint shell = Shell();
        if (shell == 0)
        {
            return null;
        }

        var (desktops, current) = ReadDesktops();
        if (GetDesktopCount(shell, out int count) < 0 || count != desktops.Length
            || FindDesktop(shell, current, out nint target) < 0 || target == 0)
        {
            return false;
        }

        bool agrees = GetDesktopId(target, out Guid id) >= 0 && id == current;
        Release(target);
        return agrees;
    }

    static nint Manager()
    {
        if (s_manager == 0)
        {
            int hr = CoCreateInstance(CLSID_VirtualDesktopManager, 0, 23 /* CLSCTX_ALL */,
                IID_IVirtualDesktopManager, out s_manager);
            if (hr < 0 || s_manager == 0)
            {
                throw new InvalidOperationException("Failed to create the virtual desktop manager");
            }
        }
        return s_manager;
    }

    /// <summary>
    /// The virtual desktop a window is on, null if Windows doesn't say.
    /// </summary>
    public static Guid? DesktopOf(nint hwnd) =>
        GetWindowDesktopId(Manager(), hwnd, out Guid id) >= 0 && id != default ? id : null;

    public static Guid? Pick(Guid[] desktops, Guid current, Guid? previous, int target)
    {
        if (target >= desktops.Length)
        {
            return null;
        }

        if (desktops[target] != current)
        {
            return desktops[target];
        }
        // Already there: go back, unless the previous desktop has been closed since
        return previous != current && previous is Guid id && Array.IndexOf(desktops, id) >= 0 ? previous : null;
    }

    /// <summary>
    /// The topmost window of a desktop that isn't minimized, 0 if there is none.
    /// </summary>
    static nint TopWindow(nint manager, Guid desktop, bool isAdmin)
    {
        // Grouped by app, so it has to be put back in z-order
        var switchable = new List<nint>();
        foreach (AppWindows group in WindowList.List(true, false, isAdmin, false))
        {
            switchable.AddRange(group.Windows);
        }

        return WindowList.All().Find(hwnd => switchable.Contains(hwnd)
            && GetWindowDesktopId(manager, hwnd, out Guid id) >= 0 && id == desktop);
    }

    /// <summary>
    /// Activates a short-lived invisible window on a desktop that has no window to activate.
    /// </summary>
    static void ActivateEmptyDesktop(nint manager, Guid desktop)
    {
        nint hwnd = CreateWindowExW(0x80000 /* WS_EX_LAYERED */, "STATIC", "", 0x80000000 /* WS_POPUP */,
            0, 0, 1, 1, 0, 0, 0, 0);
        if (hwnd == 0)
        {
            throw new InvalidOperationException("Failed to create a window");
        }
        // It has to outlive the switch, which takes about 100ms
        SetTimer(hwnd, 1, 500, &DestroyOnTimer);
        SetLayeredWindowAttributes(hwnd, 0, 0, 2 /* LWA_ALPHA */);
        ShowWindow(hwnd, 4 /* SW_SHOWNOACTIVATE */);
        if (MoveWindowToDesktop(manager, hwnd, desktop) >= 0)
        {
            WindowList.SetForeground(hwnd);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static void DestroyOnTimer(nint hwnd, uint msg, nuint id, uint time) => DestroyWindow(hwnd);

    /// <summary>
    /// The virtual desktops in order, and the current one.
    /// </summary>
    public static (Guid[] Desktops, Guid Current) ReadDesktops()
    {
        const string key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
        Span<byte> ids = stackalloc byte[16 * 128], current = stackalloc byte[16];
        int length = RegRead(key, "VirtualDesktopIDs", ids);
        if (length < 0 || RegRead(key, "CurrentVirtualDesktop", current) != 16)
        {
            throw new InvalidOperationException("Failed to find the current virtual desktop");
        }

        var desktops = new Guid[length / 16];
        for (int i = 0; i < desktops.Length; i++)
        {
            desktops[i] = new Guid(ids.Slice(i * 16, 16));
        }

        return (desktops, new Guid(current));
    }

    /// <summary>
    /// Taps an unassigned key. The number key is hidden from Windows, so without this, releasing
    /// win or alt would look like a lone press and open the start menu or a menu bar.
    /// </summary>
    static void TapDummyKey()
    {
        INPUT* inputs = stackalloc INPUT[2];
        inputs[0] = new INPUT { Type = 1, U = { Keyboard = { Vk = 0xe8 } } };
        inputs[1] = new INPUT { Type = 1, U = { Keyboard = { Vk = 0xe8, Flags = 2 /* KEYEVENTF_KEYUP */ } } };
        SendInput(2, inputs, sizeof(INPUT));
    }
}
