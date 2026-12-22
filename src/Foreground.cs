using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Skocko.Native;

namespace Skocko;

/// <summary>
/// Follows which window is in the foreground, to know whether the hotkey is blacklisted
/// there and in which order windows were opened.
/// </summary>
static unsafe class Foreground
{
    /// <summary>
    /// Whether the foreground app is in the blacklist, so the hotkey is left to it.
    /// </summary>
    public static bool InBlacklist;

    static string[] s_blacklist = [];

    /// <summary>
    /// Windows in the order they were first seen, oldest first. Windows doesn't expose the
    /// creation time of a window, but a new window normally comes to the foreground.
    /// </summary>
    static readonly List<nint> s_seen = [];

    static nint s_hook;

    public static void Start(string[] blacklist)
    {
        SetBlacklist(blacklist);

        // The real order of windows opened before us is unknown, z-order is the best guess.
        foreach (AppWindows group in WindowList.List(false, false, true, false))
        {
            SortByCreation(group.Windows);
        }

        s_hook = SetWinEventHook(3, 3 /* EVENT_SYSTEM_FOREGROUND */, 0, &OnForeground, 0, 0,
            2 /* WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS */);
        if (s_hook == 0)
        {
            throw new InvalidOperationException("Failed to watch foreground");
        }

#if DEBUG
        Log.Info("foreground watcher start");
#endif
    }

    public static void Stop() => UnhookWinEvent(s_hook);

    /// <summary>
    /// Replaces the blacklist and re-evaluates the current foreground window.
    /// </summary>
    public static void SetBlacklist(string[] blacklist)
    {
        s_blacklist = blacklist;
        UpdateBlacklisted(GetForegroundWindow());
    }

    /// <summary>
    /// Sorts windows given in z-order (topmost first) by creation, oldest first.
    /// </summary>
    public static List<nint> SortByCreation(List<nint> windows)
    {
        // Windows that never came to the foreground: the topmost is most likely the newest
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            if (!s_seen.Contains(windows[i]))
            {
                s_seen.Add(windows[i]);
            }
        }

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
        if (s_blacklist.Length == 0)
        {
            InBlacklist = false;
            return;
        }
        if (WindowList.ExeName(hwnd) is string exe)
        {
            InBlacklist = Config.Listed(s_blacklist, exe);
        }
    }
}
