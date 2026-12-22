using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Skocko.Native;

namespace Skocko;

/// <summary>
/// The windows of one app, topmost first.
/// </summary>
sealed class AppWindows(string key)
{
    public readonly string Key = key;
    public readonly List<nint> Windows = [];
}

static unsafe class WindowList
{
    const string FrameHost = @"C:\Windows\System32\ApplicationFrameHost.exe";

    static readonly List<nint> s_enumerated = [];

    /// <summary>
    /// All top-level windows, topmost first.
    /// </summary>
    public static List<nint> All()
    {
        s_enumerated.Clear();
        EnumWindows(&OnWindow, 0);
        return [.. s_enumerated];
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static int OnWindow(nint hwnd, nint lParam)
    {
        s_enumerated.Add(hwnd);
        return 1;
    }

    /// <summary>
    /// The windows a user can switch to, grouped by app, each group topmost first.
    ///
    /// Windows of apps running as administrator are only listed if we run as administrator too,
    /// as they can't be activated otherwise.
    ///
    /// Unless mergeBrowserProfiles is set, Chrome/Edge windows of different profiles are
    /// different apps. PWA windows always are.
    /// </summary>
    public static List<AppWindows> List(
        bool ignoreMinimal, bool onlyCurrentDesktop, bool isAdmin, bool mergeBrowserProfiles)
    {
        List<nint> all = All();
        var groups = new List<AppWindows>();
        foreach (nint hwnd in all)
        {
            if (!IsSwitchable(hwnd, ignoreMinimal, onlyCurrentDesktop))
            {
                continue;
            }

            uint pid = ProcessId(hwnd);
            string path = ModulePath(pid);
            if (!IsValidModulePath(path))
            {
                // A UWP app: the frame host owns this window, the app owns one inside of it
                nint owned = all.Find(other => GetWindow(other, 4 /* GW_OWNER */) == hwnd);
                if (owned == 0)
                {
                    continue;
                }

                pid = ProcessId(owned);
                path = ModulePath(pid);
                if (!IsValidModulePath(path))
                {
                    continue;
                }
            }
            if (!isAdmin && IsProcessElevated(pid))
            {
                continue;
            }

            string key = path;
            if (path.EndsWith("chrome.exe", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith("msedge.exe", StringComparison.OrdinalIgnoreCase))
            {
                key = BrowserKey(path, AppUserModelId(hwnd), mergeBrowserProfiles);
            }

            AppWindows? group = groups.Find(g => g.Key == key);
            if (group == null)
            {
                groups.Add(group = new AppWindows(key));
            }

            group.Windows.Add(hwnd);
        }
        return groups;
    }

    static bool IsSwitchable(nint hwnd, bool ignoreMinimal, bool onlyCurrentDesktop)
    {
        long style = GetWindowLongPtrW(hwnd, -16 /* GWL_STYLE */);
        long exStyle = GetWindowLongPtrW(hwnd, -20 /* GWL_EXSTYLE */);
        bool visible = (style & 0x10000000) != 0, minimized = (style & 0x20000000) != 0;
        bool tool = (exStyle & 0x80) != 0, topmost = (exStyle & 0x8) != 0;
        if (!visible || tool || topmost || (ignoreMinimal && minimized))
        {
            return false;
        }

        // Windows hides ("cloaks") windows instead of destroying them. Cloak type 2 (shell) is
        // a window on another virtual desktop, anything else is not really there.
        DwmGetWindowAttribute(hwnd, 14 /* DWMWA_CLOAKED */, out uint cloak, sizeof(uint));
        if (onlyCurrentDesktop ? cloak != 0 : (cloak | 2) != 2)
        {
            return false;
        }

        var placement = new WINDOWPLACEMENT { Length = (uint)sizeof(WINDOWPLACEMENT) };
        GetWindowPlacement(hwnd, ref placement);
        RECT rect = placement.Normal;
        if (rect.Right - rect.Left < 120 || rect.Bottom - rect.Top < 90)
        {
            return false;
        }

        char* title = stackalloc char[512];
        int length = GetWindowTextW(hwnd, title, 512);
        return length > 0 && !new ReadOnlySpan<char>(title, length).SequenceEqual("Windows Input Experience");
    }

    static bool IsValidModulePath(string path) => path != "" && path != FrameHost;

    static uint ProcessId(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        return pid;
    }

    /// <summary>
    /// Full path of the exe of a process, "" if it can't be read.
    /// </summary>
    static string ModulePath(uint pid)
    {
        nint process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, 0, pid);
        if (process == 0)
        {
            return "";
        }

        char* path = stackalloc char[1024];
        uint length = 1024;
        int ok = QueryFullProcessImageNameW(process, 0, path, ref length);
        CloseHandle(process);
        return ok != 0 ? new string(path, 0, (int)length) : "";
    }

    /// <summary>
    /// File name of the exe that owns a window, e.g. "notepad.exe".
    /// </summary>
    public static string? ExeName(nint hwnd)
    {
        string path = ModulePath(ProcessId(hwnd));
        return path == "" ? null : path[(path.LastIndexOf('\\') + 1)..];
    }

    static bool IsProcessElevated(uint pid)
    {
        nint process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, 0, pid);
        if (process == 0)
        {
            return false;
        }

        bool elevated = IsElevated(process);
        CloseHandle(process);
        return elevated;
    }

    /// <summary>
    /// Whether a process runs as administrator: elevated through UAC, at high integrity.
    /// </summary>
    public static bool IsElevated(nint process)
    {
        if (OpenProcessToken(process, 8 /* TOKEN_QUERY */, out nint token) == 0)
        {
            return false;
        }

        uint isElevated = 0, elevationType = 0;
        byte* label = stackalloc byte[512]; // TOKEN_MANDATORY_LABEL, starts with a pointer to a SID
        bool ok = GetTokenInformation(token, 20 /* TokenElevation */, &isElevated, 4, out _) != 0
            && GetTokenInformation(token, 18 /* TokenElevationType */, &elevationType, 4, out _) != 0
            && GetTokenInformation(token, 25 /* TokenIntegrityLevel */, label, 512, out _) != 0;
        CloseHandle(token);
        nint sid = *(nint*)label;
        if (!ok || sid == 0)
        {
            return false;
        }

        uint integrity = *GetSidSubAuthority(sid, (uint)(*GetSidSubAuthorityCount(sid) - 1));
        return integrity is 0x3000 or 0x4000 // high or system
            && isElevated != 0
            && elevationType == 2; // TokenElevationTypeFull
    }

    /// <summary>
    /// The id the taskbar groups a window by. Browsers put the profile and PWA app in it.
    /// </summary>
    public static string AppUserModelId(nint hwnd)
    {
        if (SHGetPropertyStoreForWindow(hwnd, IID_IPropertyStore, out nint store) < 0 || store == 0)
        {
            return "";
        }

        string id = "";
        if (GetPropertyValue(store, PKEY_AppUserModel_ID, out PROPVARIANT value) >= 0)
        {
            if (value.Vt == 31 /* VT_LPWSTR */)
            {
                id = Marshal.PtrToStringUni(value.Value) ?? "";
            }

            PropVariantClear(ref value);
        }
        Release(store);
        return id;
    }

    /// <summary>
    /// Group key of a Chrome or Edge window: "path", "path::profile", "path::profile::pwa" (Chrome)
    /// or "path::appx::pwa" (Edge).
    /// </summary>
    public static string BrowserKey(string path, string aumid, bool mergeProfiles)
    {
        string? profile = null, app = null;
        int crx = aumid.IndexOf("_crx_", StringComparison.Ordinal);
        if (crx >= 0)
        {
            // Chrome PWA: ..._crx_<app id>[.UserData.<profile>]
            string rest = aumid[(crx + 5)..];
            int dot = rest.IndexOf(".UserData.", StringComparison.Ordinal);
            app = dot >= 0 ? rest[..dot] : rest;
            profile = dot >= 0 ? rest[(dot + 10)..] : "Default";
            if (app == "" || profile == "")
            {
                return path;
            }

            return $"{path}::{profile}::{app}";
        }
        if (aumid.EndsWith("!App", StringComparison.Ordinal))
        {
            // Edge PWA: <package family name>!App
            app = aumid[..^4];
            return app == "" ? path : $"{path}::appx::{app}";
        }
        foreach (string prefix in (ReadOnlySpan<string>)["Chrome.UserData.", "MSEdge.UserData."])
        {
            if (aumid.StartsWith(prefix, StringComparison.Ordinal))
            {
                profile = aumid[prefix.Length..];
            }
        }

        return string.IsNullOrEmpty(profile) || mergeProfiles ? path : $"{path}::{profile}";
    }

    public static void SetForeground(nint hwnd)
    {
        // ref https://github.com/microsoft/PowerToys/blob/4cb72ee126caf1f720c507f6a1dbe658cd515366/src/modules/fancyzones/FancyZonesLib/WindowUtils.cpp#L191
        if (IsIconic(hwnd) != 0)
        {
            ShowWindow(hwnd, 9 /* SW_RESTORE */);
        }

        // Windows only lets the app that got the last input take the foreground,
        // so send an empty mouse event first.
        INPUT input = default;
        SendInput(1, &input, sizeof(INPUT));

        SetForegroundWindow(hwnd);
    }
}
