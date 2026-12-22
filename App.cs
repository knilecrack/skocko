using static WindowSwitcher.Native;

namespace WindowSwitcher;

/// The running app: a message loop on the main thread. The keyboard hook and the config watcher
/// post messages to it, so everything here runs on that one thread and needs no locks.
static class App
{
    public const uint WM_SWITCH_WINDOWS = WM_APP + 1;
    public const uint WM_SWITCH_WINDOWS_DONE = WM_APP + 2;
    public const uint WM_SWITCH_DESKTOP = WM_APP + 3;
    public const uint WM_RELOAD_CONFIG = WM_APP + 4;

    public const string ReloadEventName = "WindowSwitcherReloadConfigEvent";
    public const string ExitEventName = "WindowSwitcherExitEvent";

    static Config s_config = new();
    static bool s_isAdmin;
    static uint s_threadId;

    // Where the last switch left off, to keep going through the same list of windows while
    // the modifier key is held: (app, window we started from, position, windows).
    static (string App, nint Start, int Index, List<nint> Windows)? s_cycle;
    static bool s_modifierReleased = true;

    public static void Post(uint message, nuint wParam) => PostThreadMessageW(s_threadId, message, wParam, 0);

    public static void Run(Config config)
    {
        s_config = config;
        s_threadId = GetCurrentThreadId();
        s_isAdmin = WindowList.IsElevated(GetCurrentProcess());
        Log.Info($"start, admin: {s_isAdmin}");

        Foreground.Start(config.Blacklist);
        Keyboard.Start(config);
        new Thread(WatchConfig) { IsBackground = true }.Start();

        while (GetMessageW(out MSG msg, 0, 0, 0) > 0)
        {
            if (msg.Hwnd != 0 || msg.Message < WM_APP)
            {
                DispatchMessageW(msg);
                continue;
            }
            try
            {
                Handle(msg);
            }
            catch (Exception e)
            {
                Log.Error(e.ToString());
            }
        }

        Keyboard.Stop();
        Foreground.Stop();
    }

    static void Handle(MSG msg)
    {
        switch (msg.Message)
        {
            case WM_SWITCH_WINDOWS:
                SwitchWindows(GetForegroundWindow(), reverse: msg.WParam == 1);
                break;
            case WM_SWITCH_WINDOWS_DONE:
                s_modifierReleased = true;
                break;
            case WM_SWITCH_DESKTOP:
                Desktop.Switch((int)msg.WParam, s_isAdmin);
                break;
            case WM_RELOAD_CONFIG:
                ReloadConfig();
                break;
        }
    }

    /// Goes to the next window of the app that `hwnd` belongs to.
    static void SwitchWindows(nint hwnd, bool reverse)
    {
        var apps = WindowList.List(
            s_config.IgnoreMinimal, s_config.OnlyCurrentDesktop, s_isAdmin, s_config.MergeBrowserProfiles);
        string? app = null;
        List<nint> windows = [];
        foreach (var (key, group) in apps)
            if (group.Contains(hwnd)) (app, windows) = (key, group);
        int count = windows.Count;
        if (app == null || count == 1) return;

        if (s_config.CreationOrder)
        {
            List<nint> sorted = Foreground.SortByCreation(windows);
            int current = Math.Max(0, sorted.IndexOf(hwnd));
            WindowList.SetForeground(sorted[(current + (reverse ? count - 1 : 1)) % count]);
            return;
        }

        // Most recently used order: `windows` is in z-order, so [0] is the current window and
        // [1] the one used before it. Going to [1] every time would only ever toggle between
        // two windows, so while the modifier is held we walk through the list as it was at
        // the first press.
        nint start = windows[0];
        int index = 1;
        List<nint> order = windows;
        if (count > 2 && s_cycle is var (cycleApp, cycleStart, cycleIndex, cycleWindows) && cycleApp == app)
        {
            if (s_modifierReleased)
            {
                // New press: go back to the window the last cycle started from
                int i = windows.IndexOf(cycleStart);
                if (cycleStart != start && i >= 0) index = i;
            }
            else
            {
                start = cycleStart;
                // The list of the first press, minus closed windows, plus new ones
                order = cycleWindows.FindAll(windows.Contains);
                order.AddRange(windows.FindAll(window => !cycleWindows.Contains(window)));
                index = reverse
                    ? (cycleIndex == 0 ? count - 1 : cycleIndex - 1)
                    : (cycleIndex >= count - 1 ? 0 : cycleIndex + 1);
            }
        }
        s_cycle = (app, start, index, order);
        s_modifierReleased = false;
        WindowList.SetForeground(order[index]);
    }

    static void ReloadConfig()
    {
        try
        {
            Config config = Config.Load();
            Log.Init(config);
            Keyboard.Update(config);
            Foreground.SetBlacklist(config.Blacklist);
            s_config = config;
            Log.Info("configuration reloaded");
        }
        catch (Exception e)
        {
            Log.Error($"Failed to reload configuration: {e}");
            // On its own thread: a message box here would stall the keyboard hook's thread
            string message = $"Failed to reload configuration: {e.Message}";
            new Thread(() => Alert(message)) { IsBackground = true }.Start();
        }
    }

    /// Reloads the config when another instance asks for it or when the file changes,
    /// and quits when `window-switcher --exit` asks for it.
    static void WatchConfig()
    {
        using var reload = new EventWaitHandle(false, EventResetMode.AutoReset, ReloadEventName);
        using var exit = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
        WaitHandle[] events = [reload, exit];
        DateTime? modified = Config.ModifiedTime();
        while (true)
        {
            // ponytail: checks the file every 2s, use FileSystemWatcher if the wakeups ever matter
            int signaled = WaitHandle.WaitAny(events, 2000);
            if (signaled == 1)
            {
                Post(WM_QUIT, 0);
                return;
            }
            DateTime? now = Config.ModifiedTime();
            bool changed = now != null && now != modified;
            modified = now;
            if (signaled == 0 || changed) Post(WM_RELOAD_CONFIG, 0);
        }
    }
}
