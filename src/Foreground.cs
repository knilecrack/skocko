using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static WindowSwitcher.Native;

namespace WindowSwitcher;

/// Follows which window is in the foreground, to know whether the hotkey is blacklisted
/// there and in which order windows were opened.
static unsafe class Foreground
{
    /// Whether the foreground app is in the blacklist, so the hotkey is left to it.
    public static bool InBlacklist;

    static HashSet<string> s_blacklist = [];

    /// Windows in the order they were first seen, oldest first. Windows doesn't expose the
    /// creation time of a window, but a new window normally comes to the foreground.
    static readonly List<nint> s_seen = [];

    static nint s_hook;

    public static void Start(HashSet<string> blacklist)
    {
        SetBlacklist(blacklist);

        // The real order of windows opened before us is unknown, z-order is the best guess.
        foreach (List<nint> windows in WindowList.List(false, false, true, false).Values)
            SortByCreation(windows);

        s_hook = SetWinEventHook(3, 3 /* EVENT_SYSTEM_FOREGROUND */, 0, &OnForeground, 0, 0,
            2 /* WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS */);
        if (s_hook == 0) throw new InvalidOperationException("Failed to watch foreground");
        Log.Info("foreground watcher start");
    }

    public static void Stop() => UnhookWinEvent(s_hook);

    /// Replaces the blacklist and re-evaluates the current foreground window.
    public static void SetBlacklist(HashSet<string> blacklist)
    {
        s_blacklist = blacklist;
        UpdateBlacklisted(GetForegroundWindow());
    }

    /// Sorts windows given in z-order (topmost first) by creation, oldest first.
    public static List<nint> SortByCreation(List<nint> windows)
    {
        // Windows that never came to the foreground: the topmost is most likely the newest
        for (int i = windows.Count - 1; i >= 0; i--)
            if (!s_seen.Contains(windows[i])) s_seen.Add(windows[i]);
        return s_seen.FindAll(windows.Contains);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static void OnForeground(nint hook, uint eventId, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        // Remember the window and forget the closed ones, as their handles can be reused.
        if (!s_seen.Contains(hwnd))
        {
            s_seen.Add(hwnd);
            s_seen.RemoveAll(window => IsWindow(window) == 0);
        }
        UpdateBlacklisted(hwnd);
    }

    static void UpdateBlacklisted(nint hwnd)
    {
        if (s_blacklist.Count == 0)
        {
            InBlacklist = false;
            return;
        }
        if (WindowList.ExeName(hwnd) is string exe) InBlacklist = s_blacklist.Contains(exe);
    }
}
