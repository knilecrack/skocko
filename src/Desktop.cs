using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using static Skok.Native;

namespace Skok;

static unsafe class Desktop
{
    public const uint ModWin = 1, ModCtrl = 2, ModShift = 4, ModAlt = 8;

    /// The desktop that the last switch left.
    static Guid? s_previous;
    static nint s_manager; // IVirtualDesktopManager

    /// Parses e.g. "win+ctrl+shift" into a set of Mod* flags.
    public static uint? ParseModifiers(string value)
    {
        uint mods = 0;
        foreach (string key in value.Split('+'))
        {
            switch (key.Trim().ToLowerInvariant())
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

    /// The modifier keys currently held, as Mod* flags.
    public static uint PressedModifiers()
    {
        uint mods = 0;
        if (IsPressed(0x5b) || IsPressed(0x5c)) mods |= ModWin; // VK_LWIN, VK_RWIN
        if (IsPressed(0x11)) mods |= ModCtrl; // VK_CONTROL
        if (IsPressed(0x10)) mods |= ModShift; // VK_SHIFT
        if (IsPressed(0x12)) mods |= ModAlt; // VK_MENU
        return mods;
    }

    static bool IsPressed(int virtualKey) => GetAsyncKeyState(virtualKey) < 0;

    /// Goes to the virtual desktop at `target` (zero-based), or back to the previous one if
    /// already there. Does nothing if there is no such desktop.
    ///
    /// Windows has no public API for this, but it follows the focus: activating a window brings
    /// up its desktop in one go, unlike Win+Ctrl+Left/Right which takes about a second per desktop.
    public static void Switch(int target, bool isAdmin)
    {
        TapDummyKey();

        var (desktops, current) = ReadDesktops();
        if (Pick(desktops, current, s_previous, target) is not Guid desktop) return;

        nint manager = Manager();
        nint window = TopWindow(manager, desktop, isAdmin);
        if (window != 0) WindowList.SetForeground(window);
        else ActivateEmptyDesktop(manager, desktop);
        s_previous = current;
    }

    static nint Manager()
    {
        if (s_manager == 0)
        {
            int hr = CoCreateInstance(CLSID_VirtualDesktopManager, 0, 23 /* CLSCTX_ALL */,
                IID_IVirtualDesktopManager, out s_manager);
            if (hr < 0 || s_manager == 0)
                throw new InvalidOperationException($"Failed to create virtual desktop manager, 0x{hr:x8}");
        }
        return s_manager;
    }

    /// The virtual desktop a window is on, null if Windows doesn't say.
    public static Guid? DesktopOf(nint hwnd) =>
        GetWindowDesktopId(Manager(), hwnd, out Guid id) >= 0 && id != default ? id : null;

    public static Guid? Pick(Guid[] desktops, Guid current, Guid? previous, int target)
    {
        if (target >= desktops.Length) return null;
        if (desktops[target] != current) return desktops[target];
        // Already there: go back, unless the previous desktop has been closed since
        return previous != current && previous is Guid id && desktops.Contains(id) ? previous : null;
    }

    /// The topmost window of a desktop that isn't minimized, 0 if there is none.
    static nint TopWindow(nint manager, Guid desktop, bool isAdmin)
    {
        // Grouped by app, so it has to be put back in z-order
        var switchable = new HashSet<nint>();
        foreach (List<nint> windows in WindowList.List(true, false, isAdmin, false).Values)
            switchable.UnionWith(windows);
        return WindowList.All().Find(hwnd => switchable.Contains(hwnd)
            && GetWindowDesktopId(manager, hwnd, out Guid id) >= 0 && id == desktop);
    }

    /// Activates a short-lived invisible window on a desktop that has no window to activate.
    static void ActivateEmptyDesktop(nint manager, Guid desktop)
    {
        nint hwnd = CreateWindowExW(0x80000 /* WS_EX_LAYERED */, "STATIC", "", 0x80000000 /* WS_POPUP */,
            0, 0, 1, 1, 0, 0, 0, 0);
        if (hwnd == 0) throw new InvalidOperationException("Failed to create a window");
        // It has to outlive the switch, which takes about 100ms
        SetTimer(hwnd, 1, 500, &DestroyOnTimer);
        SetLayeredWindowAttributes(hwnd, 0, 0, 2 /* LWA_ALPHA */);
        ShowWindow(hwnd, 4 /* SW_SHOWNOACTIVATE */);
        if (MoveWindowToDesktop(manager, hwnd, desktop) >= 0) WindowList.SetForeground(hwnd);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static void DestroyOnTimer(nint hwnd, uint msg, nuint id, uint time) => DestroyWindow(hwnd);

    /// The virtual desktops in order, and the current one.
    static (Guid[] Desktops, Guid Current) ReadDesktops()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops");
        if (key?.GetValue("VirtualDesktopIDs") is not byte[] ids
            || key.GetValue("CurrentVirtualDesktop") is not byte[] { Length: 16 } current)
            throw new InvalidOperationException("Failed to find the current virtual desktop");

        var desktops = new Guid[ids.Length / 16];
        for (int i = 0; i < desktops.Length; i++) desktops[i] = new Guid(ids.AsSpan(i * 16, 16));
        return (desktops, new Guid(current));
    }

    /// Taps an unassigned key. The number key is hidden from Windows, so without this, releasing
    /// win or alt would look like a lone press and open the start menu or a menu bar.
    static void TapDummyKey()
    {
        INPUT* inputs = stackalloc INPUT[2];
        inputs[0] = new INPUT { Type = 1, U = { Keyboard = { Vk = 0xe8 } } };
        inputs[1] = new INPUT { Type = 1, U = { Keyboard = { Vk = 0xe8, Flags = 2 /* KEYEVENTF_KEYUP */ } } };
        SendInput(2, inputs, sizeof(INPUT));
    }
}
