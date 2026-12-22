using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Skocko.Native;

namespace Skocko;

/// <summary>
/// The low-level keyboard hook. Windows calls OnKey for every key event of the whole system,
/// on the thread that installed the hook, and silently removes the hook if it is slow. So OnKey
/// only updates a few fields and posts a message; the work happens later in App.Handle.
/// </summary>
static unsafe class Keyboard
{
    static Hotkey[] s_hotkeys = [];
    /// <summary>
    /// Modifiers that go to a virtual desktop together with a number key, 0 if disabled.
    /// </summary>
    static uint s_desktopModifiers;

    /// <summary>
    /// Modifiers that move the active window to the next desktop together with an arrow key, 0 if disabled.
    /// </summary>
    static uint s_moveModifiers;
    /// <summary>
    /// Number key that last switched the desktop and is still held, so that key repeat is ignored.
    /// </summary>
    static uint s_heldDesktopKey;
    /// <summary>
    /// The last hotkey key pressed, to tell when its modifier is released.
    /// </summary>
    static uint s_previousKey;
    static bool s_shiftPressed;
    static nint s_hook;

    public static void Start(Config config)
    {
        Update(config);
        s_hook = SetWindowsHookExW(13 /* WH_KEYBOARD_LL */, &OnKey, GetModuleHandleW(0), 0);
        if (s_hook == 0)
        {
            throw new InvalidOperationException("Failed to set keyboard hook");
        }

#if DEBUG
        Log.Info("keyboard listener start");
#endif
    }

    public static void Stop() => UnhookWindowsHookEx(s_hook);

    public static void Update(Config config)
    {
        s_hotkeys = [.. config.Hotkeys];
        s_desktopModifiers = config.DesktopModifiers;
        s_moveModifiers = config.MoveModifiers;
    }

    /// <summary>
    /// Returning 1 hides the key from Windows and all other apps.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static nint OnKey(int code, nuint wParam, nint lParam)
    {
        if (code < 0)
        {
            return CallNextHookEx(0, code, wParam, lParam);
        }

        var key = (KBDLLHOOKSTRUCT*)lParam;
        uint scanCode = key->ScanCode;
        bool pressed = (key->Flags & 0x80 /* LLKHF_UP */) == 0;

        if (scanCode is 0x2a or 0x36)
        {
            s_shiftPressed = pressed; // left and right shift
        }

        // number keys 1-9
        if (scanCode is >= 0x02 and <= 0x0a)
        {
            bool held = s_heldDesktopKey == scanCode;
            if (!pressed)
            {
                if (held)
                {
                    s_heldDesktopKey = 0;
                }
            }
            else if (s_desktopModifiers != 0 && Desktop.PressedModifiers() == s_desktopModifiers)
            {
                if (!held)
                {
                    s_heldDesktopKey = scanCode;
                    App.Post(App.WM_SWITCH_DESKTOP, scanCode - 0x02);
                }
                return 1;
            }
        }

        // left and right arrow
        if (pressed && key->VkCode is 0x25 or 0x27 && s_moveModifiers != 0 && Desktop.PressedModifiers() == s_moveModifiers)
        {
            App.Post(App.WM_MOVE_WINDOW, key->VkCode == 0x27 ? 1u : 0u);
            return 1;
        }

        bool isModifier = false, done = false;
        foreach (Hotkey hotkey in s_hotkeys)
        {
            if (scanCode != hotkey.Mod0 && scanCode != hotkey.Mod1)
            {
                continue;
            }

            isModifier = true;
            hotkey.ModifierPressed = pressed;
            if (!pressed && s_previousKey == hotkey.Code)
            {
                done = true;
            }
        }

        if (done)
        {
            App.Post(App.WM_SWITCH_WINDOWS_DONE, 0);
        }

        if (!isModifier && pressed && !Foreground.InBlacklist)
        {
            foreach (Hotkey hotkey in s_hotkeys)
            {
                if (!hotkey.ModifierPressed || scanCode != hotkey.Code)
                {
                    continue;
                }

                s_previousKey = scanCode;
                App.Post(App.WM_SWITCH_WINDOWS, s_shiftPressed ? 1u : 0u); // shift = backwards
                return 1;
            }
        }
        return CallNextHookEx(0, code, wParam, lParam);
    }
}
