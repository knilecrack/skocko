using System.Runtime.InteropServices;
using System.Text;

namespace Skocko;

/// A modifier + key pair, as keyboard scan codes.
sealed class Hotkey
{
    public uint Mod0, Mod1; // left and right variant of the modifier
    public uint Code;
    public bool ModifierPressed; // state kept by the keyboard hook

    /// Parses e.g. "alt + `" or "win+tab". Returns null if it isn't a valid hotkey.
    public static Hotkey? Parse(string value)
    {
        string[] keys = value.ToLowerInvariant().Replace(" ", "").Replace("vk_", "").Split('+');
        if (keys.Length != 2) return null;
        (uint, uint)? modifier = keys[0] switch
        {
            "win" => (0x5b, 0x5c),
            "alt" => (0x38, 0x38),
            "ctrl" => (0x1d, 0x1d),
            _ => null,
        };
        if (modifier is not var (mod0, mod1) || !ScanCodes.TryGetValue(keys[1], out uint code)) return null;
        return new Hotkey { Mod0 = mod0, Mod1 = mod1, Code = code };
    }

    // see <https://kbdlayout.info/kbdus/overview+scancodes>
    static readonly Dictionary<string, uint> ScanCodes = new()
    {
        ["esc"] = 0x01, ["escape"] = 0x01,
        ["1"] = 0x02, ["!"] = 0x02, ["2"] = 0x03, ["@"] = 0x03, ["3"] = 0x04, ["#"] = 0x04,
        ["4"] = 0x05, ["$"] = 0x05, ["5"] = 0x06, ["%"] = 0x06, ["6"] = 0x07, ["^"] = 0x07,
        ["7"] = 0x08, ["&"] = 0x08, ["8"] = 0x09, ["*"] = 0x09, ["9"] = 0x0a, ["("] = 0x0a,
        ["0"] = 0x0b, [")"] = 0x0b,
        ["-"] = 0x0c, ["_"] = 0x0c, ["oem_minus"] = 0x0c,
        ["="] = 0x0d, ["oem_plus"] = 0x0d,
        ["bs"] = 0x0e, ["backspace"] = 0x0e, ["tab"] = 0x0f,
        ["q"] = 0x10, ["w"] = 0x11, ["e"] = 0x12, ["r"] = 0x13, ["t"] = 0x14, ["y"] = 0x15,
        ["u"] = 0x16, ["i"] = 0x17, ["o"] = 0x18, ["p"] = 0x19,
        ["{"] = 0x1a, ["["] = 0x1a, ["oem_4"] = 0x1a, ["}"] = 0x1b, ["]"] = 0x1b, ["oem_6"] = 0x1b,
        ["enter"] = 0x1c, ["return"] = 0x1c,
        ["a"] = 0x1e, ["s"] = 0x1f, ["d"] = 0x20, ["f"] = 0x21, ["g"] = 0x22, ["h"] = 0x23,
        ["j"] = 0x24, ["k"] = 0x25, ["l"] = 0x26,
        [":"] = 0x27, [";"] = 0x27, ["oem_1"] = 0x27, ["\""] = 0x28, ["'"] = 0x28, ["oem_7"] = 0x28,
        ["~"] = 0x29, ["`"] = 0x29, ["oem_3"] = 0x29, ["|"] = 0x2b, ["\\"] = 0x2b, ["oem_5"] = 0x2b,
        ["z"] = 0x2c, ["x"] = 0x2d, ["c"] = 0x2e, ["v"] = 0x2f, ["b"] = 0x30, ["n"] = 0x31, ["m"] = 0x32,
        ["<"] = 0x33, [","] = 0x33, ["oem_comma"] = 0x33, [">"] = 0x34, ["."] = 0x34, ["oem_period"] = 0x34,
        ["?"] = 0x35, ["/"] = 0x35, ["oem_2"] = 0x35,
        ["space"] = 0x39, ["capslock"] = 0x3a,
        ["f1"] = 0x3b, ["f2"] = 0x3c, ["f3"] = 0x3d, ["f4"] = 0x3e, ["f5"] = 0x3f, ["f6"] = 0x40,
        ["f7"] = 0x41, ["f8"] = 0x42, ["f9"] = 0x43, ["f10"] = 0x44,
        ["numlock"] = 0x45, ["scrolllock"] = 0x46,
        ["home"] = 0x47, ["up"] = 0x48, ["pageup"] = 0x49, ["left"] = 0x4b, ["right"] = 0x4d,
        ["end"] = 0x4f, ["down"] = 0x50, ["pagedown"] = 0x51, ["insert"] = 0x52, ["delete"] = 0x53,
        ["prtsc"] = 0x54, ["printscreen"] = 0x54, ["oem_102"] = 0x56,
        ["f11"] = 0x57, ["f12"] = 0x58, ["menu"] = 0x5d,
    };
}

sealed class Config
{
    public LogLevel LogLevel = LogLevel.Info;
    public string? LogFile;
    public List<Hotkey> Hotkeys = [Hotkey.Parse("alt+`")!];
    public HashSet<string> Blacklist = new(StringComparer.OrdinalIgnoreCase);
    public bool IgnoreMinimal, MergeBrowserProfiles, CreationOrder;
    public bool DesktopsEnable;
    public uint DesktopsModifiers = Desktop.ModWin | Desktop.ModCtrl | Desktop.ModShift;
    bool? _onlyCurrentDesktop;

    /// Modifiers that go to a desktop together with a number key, 0 if disabled.
    public uint DesktopModifiers => DesktopsEnable ? DesktopsModifiers : 0;

    /// "auto" follows Settings > System > Multitasking > Virtual Desktops.
    public bool OnlyCurrentDesktop
    {
        get
        {
            if (_onlyCurrentDesktop is bool only) return only;
            uint filter = 1; // stays 1 if the value isn't there
            Native.RegRead(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced",
                "VirtualDesktopAltTabFilter", MemoryMarshal.AsBytes(new Span<uint>(ref filter)));
            return filter != 0;
        }
    }

    /// Reads the config file. A missing file gives the defaults, an invalid value throws.
    public static Config Load()
    {
        string path = FilePath();
        if (!Native.FileExists(path)) return new Config();
        ReadOnlySpan<byte> bytes = Native.ReadFile(path)
            ?? throw new InvalidOperationException("Failed to read the config file");
        if (bytes.StartsWith("\uFEFF"u8)) bytes = bytes[3..]; // byte order mark
        return Parse(Encoding.UTF8.GetString(bytes));
    }

    public static Config Parse(string text)
    {
        var ini = ParseIni(text);
        var config = new Config();

        if (ini.TryGetValue("log.level", out string? v))
        {
            config.LogLevel = v.ToLowerInvariant() switch
            {
                "off" => LogLevel.Off,
                "error" => LogLevel.Error,
                "warn" => LogLevel.Warn,
                "info" => LogLevel.Info,
                "debug" => LogLevel.Debug,
                "trace" => LogLevel.Trace,
                _ => config.LogLevel,
            };
        }
        if (ini.TryGetValue("log.path", out v) && v != "")
            config.LogFile = Path.Combine(AppContext.BaseDirectory, v.Replace(@"\\", @"\"));

        if (ini.TryGetValue("switch-windows.hotkey", out v) && v != "")
        {
            config.Hotkeys = [];
            foreach (string part in v.Split("||", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                config.Hotkeys.Add(Hotkey.Parse(part) ?? throw new FormatException("Invalid switch windows hotkey"));
            if (config.Hotkeys.Count == 0) throw new FormatException("Invalid switch windows hotkey");
        }
        if (ini.TryGetValue("switch-windows.blacklist", out v))
            config.Blacklist.UnionWith(v.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        config.IgnoreMinimal = Bool(ini, "switch-windows.ignore_minimal") ?? false;
        config.MergeBrowserProfiles = Bool(ini, "switch-windows.merge_browser_profiles") ?? false;
        config.CreationOrder = Bool(ini, "switch-windows.creation_order") ?? false;
        config._onlyCurrentDesktop = Bool(ini, "switch-windows.only_current_desktop");

        config.DesktopsEnable = Bool(ini, "switch-desktops.enable") ?? false;
        if (ini.TryGetValue("switch-desktops.modifiers", out v) && v != "")
            config.DesktopsModifiers = Desktop.ParseModifiers(v)
                ?? throw new FormatException("Invalid switch desktops modifiers");
        return config;
    }

    /// "section.key" -> value. Lines starting with # or ; are comments.
    static Dictionary<string, string> ParseIni(string text)
    {
        var values = new Dictionary<string, string>();
        string section = "";
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] is '#' or ';') continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                section = line[1..^1].Trim() + ".";
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq > 0) values[section + line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        return values;
    }

    static bool? Bool(Dictionary<string, string> ini, string key) => ini.GetValueOrDefault(key) switch
    {
        "yes" or "true" or "on" or "1" => true,
        "no" or "false" or "off" or "0" => false,
        _ => null,
    };

    /// %LOCALAPPDATA%\WindowSwitcher\window-switcher.ini, or the one next to the exe if that
    /// is the only one that exists.
    public static string FilePath()
    {
        const string name = "window-switcher.ini";
        string userDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowSwitcher");
        string exeFile = Path.Combine(AppContext.BaseDirectory, name);
        if (!Native.DirectoryExists(userDir) && Native.FileExists(exeFile)) return exeFile;
        return Path.Combine(userDir, name);
    }

    /// Last modification time of the config file, 0 if it doesn't exist.
    public static long ModifiedTime() => Native.LastWriteTime(FilePath());

    /// Opens the config file in Notepad, creating it from the default one if needed.
    public static void Edit()
    {
        string path = FilePath();
        if (!Native.FileExists(path))
        {
            Native.CreateDirectoryW(Path.GetDirectoryName(path)!, 0);
            string defaults = Path.Combine(AppContext.BaseDirectory, "window-switcher.ini");
            if (Native.CopyFileW(defaults, path, 1) == 0) Native.WriteFile(path, []);
        }
        if (Native.Run($"notepad.exe \"{path}\"", wait: false) < 0)
            throw new InvalidOperationException("Failed to start Notepad");
    }
}
