using System.Runtime.CompilerServices;

namespace Skocko;

/// <summary>
/// Checks of the logic that needs no real windows. There is no console to print to,
/// so the exit code is 0 if all pass, else the line number of the first check that failed.
/// </summary>
static class SelfTest
{
    static int s_failedLine;

    public static int Run()
    {
        // hotkeys
        Check(Hotkey.Parse("alt + `") is { Mod0: 0x38, Mod1: 0x38, Code: 0x29 });
        Check(Hotkey.Parse("Win+VK_TAB") is { Mod0: 0x5b, Mod1: 0x5c, Code: 0x0f });
        Check(Hotkey.Parse("shift+a") == null);
        Check(Hotkey.Parse("alt") == null);

        // config
        Config config = Config.Parse("""
            # comment
            [switch-windows]
            hotkey = alt+` || ctrl+tab
            blacklist = foo.exe, , Bar.exe
            creation_order = yes
            [log]
            level = debug
            """);
        Check(config.Hotkeys.Count == 2 && config.Hotkeys[1].Mod0 == 0x1d);
        Check(config.Blacklist.Length == 2 && Config.Listed(config.Blacklist, "bar.exe"));
        Check(config.CreationOrder && !config.IgnoreMinimal && config.LogLevel == LogLevel.Debug);
        Check(Config.Parse("").Hotkeys.Count == 1);
        Check(Config.Parse("[switch-windows]\nblacklist =").Blacklist.Length == 0);
        Check(Config.Parse("[switch-windows]\nonly_current_desktop = yes").OnlyCurrentDesktop);
        Check(!Config.Parse("[switch-windows]\nonly_current_desktop = no").OnlyCurrentDesktop);
        // "auto" follows the Windows setting, like no setting at all. This only catches "auto"
        // being read as "no" on a machine where Windows says "current desktop only", the default.
        Check(Config.Parse("[switch-windows]\nonly_current_desktop = auto").OnlyCurrentDesktop
            == new Config().OnlyCurrentDesktop);
        Check(new Config().DesktopModifiers == 0);
        Check(new Config().MoveModifiers == 0);
        Check(Config.Parse("[switch-desktops]\nmove_window_modifiers = win+ctrl+shift").MoveModifiers == 7);
        Check(Throws(() => Config.Parse("[switch-desktops]\nmove_window_modifiers = win+left")));
        Check(Config.Parse("[switch-desktops]\nenable = yes").DesktopModifiers == 7);
        Check(Throws(() => Config.Parse("[switch-desktops]\nmodifiers = win+foo")));
        Check(Throws(() => Config.Parse("[switch-windows]\nhotkey = shift+a")));

        // desktops
        Check(Desktop.ParseModifiers("Win + ctrl+shift") == 7);
        Check(Desktop.ParseModifiers("alt") == Desktop.ModAlt);
        Check(Desktop.ParseModifiers("") == null);
        Check(Desktop.ParseModifiers("win+1") == null);
        Guid[] ids = [Id(1), Id(2), Id(3)];
        Check(Desktop.Pick(ids, ids[0], null, 2) == ids[2]);
        Check(Desktop.Pick(ids, ids[0], ids[1], 2) == ids[2]);
        Check(Desktop.Pick(ids, ids[2], ids[0], 2) == ids[0]); // already there: go back
        Check(Desktop.Pick(ids, ids[2], null, 2) == null);
        Check(Desktop.Pick(ids, ids[2], ids[2], 2) == null);
        Check(Desktop.Pick(ids, ids[2], Id(9), 2) == null); // previous desktop was closed
        Check(Desktop.Pick(ids, ids[2], ids[0], 3) == null); // no such desktop

        // creation order
        Check(Foreground.SortByCreation([3, 2, 1]) is [1, 2, 3]);
        Check(Foreground.SortByCreation([2, 3, 1]) is [1, 2, 3]); // z-order changed, creation didn't
        Check(Foreground.SortByCreation([4, 1, 3]) is [1, 3, 4]); // new windows last, closed skipped

        // browser grouping
        const string chrome = @"C:\chrome.exe", edge = @"C:\msedge.exe";
        Check(WindowList.BrowserKey(chrome, "", false) == chrome);
        Check(WindowList.BrowserKey(chrome, "Chrome", false) == chrome);
        Check(WindowList.BrowserKey(chrome, "Chrome.UserData.Profile1", false) == chrome + "::Profile1");
        Check(WindowList.BrowserKey(chrome, "Chrome.UserData.Profile1", true) == chrome);
        Check(WindowList.BrowserKey(chrome, "Chrome._crx_abc", true) == chrome + "::Default::abc");
        Check(WindowList.BrowserKey(chrome, "Chrome._crx_abc.UserData.Profile2", true) == chrome + "::Profile2::abc");
        Check(WindowList.BrowserKey(edge, "MSEdge.UserData.Work", false) == edge + "::Work");
        Check(WindowList.BrowserKey(edge, "Some.Package_8wekyb!App", true) == edge + "::appx::Some.Package_8wekyb");

        // the real window list: must not crash, and this very session has at least one window
        List<nint> all = WindowList.All();
        Check(all.Count > 0);
        WindowList.List(false, false, false, false);

        // files and the registry by hand: the real config loads, and we are on one of the desktops
        Config.Load();
        _ = new Config().OnlyCurrentDesktop;
        var (desktops, current) = Desktop.ReadDesktops();
        Check(Array.IndexOf(desktops, current) >= 0);
        Check(Native.CurrentUserSid().StartsWith("S-1-"));
        Check(Native.Run("cmd /c exit 7", wait: true) == 7);

        // the shell's undocumented desktop interface: fine if absent, but if it is there it has to
        // agree with the registry, or we would be calling into the wrong layout
        Check(Desktop.ShellAgrees() != false);

        // COM by hand: some window has to be on a virtual desktop, and reading the app id of
        // every window must not crash
        Check(all.Exists(hwnd => Desktop.DesktopOf(hwnd) != null));
        foreach (nint hwnd in all)
        {
            WindowList.AppUserModelId(hwnd);
        }

        return s_failedLine;
    }

    static Guid Id(int n) => new(n, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    static void Check(bool ok, [CallerLineNumber] int line = 0)
    {
        if (!ok && s_failedLine == 0)
        {
            s_failedLine = line;
        }
    }

    static bool Throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (FormatException)
        {
            return true;
        }
    }
}
