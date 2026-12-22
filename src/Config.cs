using System.Runtime.InteropServices;
using System.Text;

namespace Skocko;

/// <summary>
/// A modifier + key pair, as keyboard scan codes.
/// </summary>
sealed class Hotkey
{
    public uint Mod0, Mod1; // left and right variant of the modifier
    public uint Code;
    public bool ModifierPressed; // state kept by the keyboard hook

    /// <summary>
    /// Parses e.g. "alt + `" or "win+tab". Returns null if it isn't a valid hotkey.
    /// </summary>
    public static Hotkey? Parse(string value)
    {
        List<string> keys = Config.Split(value.ToLowerInvariant().Replace(" ", "").Replace("vk_", ""), '+');
        if (keys.Count != 2)
        {
            return null;
        }

        (uint, uint)? modifier = keys[0] switch
        {
            "win" => (0x5b, 0x5c),
            "alt" => (0x38, 0x38),
            "ctrl" => (0x1d, 0x1d),
            _ => null,
        };
        uint code = ScanCode(keys[1]);
        if (modifier is not var (mod0, mod1) || code == 0)
        {
            return null;
        }

        return new Hotkey { Mod0 = mod0, Mod1 = mod1, Code = code };
    }

    // see <https://kbdlayout.info/kbdus/overview+scancodes>
    /// <summary>
    /// The scan code of a key by its name, 0 if there is no such key.
    /// </summary>
    static uint ScanCode(string key) => key switch
    {
        "esc" or "escape" => 0x01,
        "1" or "!" => 0x02,
        "2" or "@" => 0x03,
        "3" or "#" => 0x04,
        "4" or "$" => 0x05,
        "5" or "%" => 0x06,
        "6" or "^" => 0x07,
        "7" or "&" => 0x08,
        "8" or "*" => 0x09,
        "9" or "(" => 0x0a,
        "0" or ")" => 0x0b,
        "-" or "_" or "oem_minus" => 0x0c,
        "=" or "oem_plus" => 0x0d,
        "bs" or "backspace" => 0x0e,
        "tab" => 0x0f,
        "q" => 0x10,
        "w" => 0x11,
        "e" => 0x12,
        "r" => 0x13,
        "t" => 0x14,
        "y" => 0x15,
        "u" => 0x16,
        "i" => 0x17,
        "o" => 0x18,
        "p" => 0x19,
        "{" or "[" or "oem_4" => 0x1a,
        "}" or "]" or "oem_6" => 0x1b,
        "enter" or "return" => 0x1c,
        "a" => 0x1e,
        "s" => 0x1f,
        "d" => 0x20,
        "f" => 0x21,
        "g" => 0x22,
        "h" => 0x23,
        "j" => 0x24,
        "k" => 0x25,
        "l" => 0x26,
        ":" or ";" or "oem_1" => 0x27,
        "\"" or "'" or "oem_7" => 0x28,
        "~" or "`" or "oem_3" => 0x29,
        "|" or "\\" or "oem_5" => 0x2b,
        "z" => 0x2c,
        "x" => 0x2d,
        "c" => 0x2e,
        "v" => 0x2f,
        "b" => 0x30,
        "n" => 0x31,
        "m" => 0x32,
        "<" or "," or "oem_comma" => 0x33,
        ">" or "." or "oem_period" => 0x34,
        "?" or "/" or "oem_2" => 0x35,
        "space" => 0x39,
        "capslock" => 0x3a,
        "f1" => 0x3b,
        "f2" => 0x3c,
        "f3" => 0x3d,
        "f4" => 0x3e,
        "f5" => 0x3f,
        "f6" => 0x40,
        "f7" => 0x41,
        "f8" => 0x42,
        "f9" => 0x43,
        "f10" => 0x44,
        "numlock" => 0x45,
        "scrolllock" => 0x46,
        "home" => 0x47,
        "up" => 0x48,
        "pageup" => 0x49,
        "left" => 0x4b,
        "right" => 0x4d,
        "end" => 0x4f,
        "down" => 0x50,
        "pagedown" => 0x51,
        "insert" => 0x52,
        "delete" => 0x53,
        "prtsc" or "printscreen" => 0x54,
        "oem_102" => 0x56,
        "f11" => 0x57,
        "f12" => 0x58,
        "menu" => 0x5d,
        _ => 0,
    };
}

sealed class Config
{
    public LogLevel LogLevel = LogLevel.Info;
    public string? LogFile;
    public List<Hotkey> Hotkeys = [Hotkey.Parse("alt+`")!];
    public string[] Blacklist = [];
    public bool IgnoreMinimal, MergeBrowserProfiles, CreationOrder;
    public bool DesktopsEnable;
    public uint DesktopsModifiers = Desktop.ModWin | Desktop.ModCtrl | Desktop.ModShift;
    private bool? _onlyCurrentDesktop;

    /// <summary>
    /// Modifiers that go to a desktop together with a number key, 0 if disabled.
    /// </summary>
    public uint DesktopModifiers => DesktopsEnable ? DesktopsModifiers : 0;

    /// <summary>
    /// Modifiers that move the active window to the next desktop together with an arrow key, 0 if disabled.
    /// </summary>
    public uint MoveModifiers;

    /// <summary>
    /// "auto" follows Settings > System > Multitasking > Virtual Desktops.
    /// </summary>
    public bool OnlyCurrentDesktop
    {
        get
        {
            if (_onlyCurrentDesktop is bool only)
            {
                return only;
            }

            uint filter = 1; // stays 1 if the value isn't there
            Native.RegRead(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced",
                "VirtualDesktopAltTabFilter", MemoryMarshal.AsBytes(new Span<uint>(ref filter)));
            return filter != 0;
        }
    }

    /// <summary>
    /// Reads the config file. A missing file gives the defaults, an invalid value throws.
    /// </summary>
    public static Config Load()
    {
        string path = FilePath();
        if (!Native.FileExists(path))
        {
            return new Config();
        }

        ReadOnlySpan<byte> bytes = Native.ReadFile(path)
            ?? throw new InvalidOperationException("Failed to read the config file");
        if (bytes.StartsWith("\uFEFF"u8))
        {
            bytes = bytes[3..]; // byte order mark
        }

        return Parse(Encoding.UTF8.GetString(bytes));
    }

    public static Config Parse(string text)
    {
        var ini = ParseIni(text);
        var config = new Config();

        string? v = Get(ini, "log.level");
        if (v != null)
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
        v = Get(ini, "log.path");
        if (v is not (null or ""))
        {
            v = v.Replace(@"\\", @"\");
            config.LogFile = v.Contains(':') ? v : AppContext.BaseDirectory + v;
        }

        v = Get(ini, "switch-windows.hotkey");
        if (v is not (null or ""))
        {
            config.Hotkeys = [];
            // Hotkeys are separated by "||". A single "|" is a key, so make the separator one
            // character that can't be in the value before splitting.
            foreach (string part in Split(v.Replace("||", "\n"), '\n'))
            {
                if (part != "")
                {
                    config.Hotkeys.Add(Hotkey.Parse(part) ?? throw new FormatException("Invalid switch windows hotkey"));
                }
            }

            if (config.Hotkeys.Count == 0)
            {
                throw new FormatException("Invalid switch windows hotkey");
            }
        }
        v = Get(ini, "switch-windows.blacklist");
        if (v != null)
        {
            List<string> names = Split(v, ',');
            names.RemoveAll(name => name == "");
            config.Blacklist = names.ToArray();
        }

        config.IgnoreMinimal = Bool(ini, "switch-windows.ignore_minimal") ?? false;
        config.MergeBrowserProfiles = Bool(ini, "switch-windows.merge_browser_profiles") ?? false;
        config.CreationOrder = Bool(ini, "switch-windows.creation_order") ?? false;
        // Stays null for "auto" or when it isn't set, which means: follow the Windows setting
        config._onlyCurrentDesktop = Bool(ini, "switch-windows.only_current_desktop");

        v = Get(ini, "switch-desktops.move_window_modifiers");
        if (v is not (null or ""))
        {
            config.MoveModifiers = Desktop.ParseModifiers(v)
                ?? throw new FormatException("Invalid move window modifiers");
        }

        config.DesktopsEnable = Bool(ini, "switch-desktops.enable") ?? false;
        v = Get(ini, "switch-desktops.modifiers");
        if (v is not (null or ""))
        {
            config.DesktopsModifiers = Desktop.ParseModifiers(v)
                ?? throw new FormatException("Invalid switch desktops modifiers");
        }

        return config;
    }

    /// <summary>
    /// The settings of an ini file as a flat list: "section.key", value, "section.key", value...
    /// Lines starting with # or ; are comments.
    /// </summary>
    static List<string> ParseIni(string text)
    {
        var values = new List<string>();
        string section = "";
        foreach (string line in Split(text, '\n'))
        {
            if (line.Length == 0 || line[0] is '#' or ';')
            {
                continue;
            }

            if (line[0] == '[' && line[^1] == ']')
            {
                section = line[1..^1].Trim() + ".";
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq > 0)
            {
                values.Add(section + line[..eq].Trim());
                values.Add(line[(eq + 1)..].Trim());
            }
        }
        return values;
    }

    /// <summary>
    /// The parts of a text between separators, each without the white space around it. Our own,
    /// as string.Split brings 8 KB of code along.
    /// </summary>
    public static List<string> Split(string text, char separator)
    {
        var parts = new List<string>();
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i == text.Length || text[i] == separator)
            {
                parts.Add(text[start..i].Trim());
                start = i + 1;
            }
        }
        return parts;
    }

    /// <summary>
    /// The value of a setting, null if it isn't there. The last one wins if it is there twice.
    /// </summary>
    static string? Get(List<string> ini, string key)
    {
        for (int i = ini.Count - 2; i >= 0; i -= 2)
        {
            if (ini[i] == key)
            {
                return ini[i + 1];
            }
        }
        return null;
    }

    /// <summary>
    /// Whether an exe name is in a blacklist, ignoring case.
    /// </summary>
    public static bool Listed(string[] blacklist, string exe)
    {
        foreach (string entry in blacklist)
        {
            if (entry.Equals(exe, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    static bool? Bool(List<string> ini, string key) => Get(ini, key) switch
    {
        "yes" or "true" or "on" or "1" => true,
        "no" or "false" or "off" or "0" => false,
        _ => null,
    };

    /// <summary>
    /// %LOCALAPPDATA%\Skocko\skocko.ini, or the one next to the exe if that
    /// is the only one that exists.
    /// </summary>
    public static string FilePath()
    {
        const string name = "skocko.ini";
        string userDir = Environment.GetEnvironmentVariable("LOCALAPPDATA") + @"\Skocko";
        string exeFile = AppContext.BaseDirectory + name; // ends with a backslash
        if (!Native.DirectoryExists(userDir) && Native.FileExists(exeFile))
        {
            return exeFile;
        }

        return userDir + @"\" + name;
    }

    /// <summary>
    /// Last modification time of the config file, 0 if it doesn't exist.
    /// </summary>
    public static long ModifiedTime() => Native.LastWriteTime(FilePath());

    /// <summary>
    /// Opens the config file in Notepad, creating it from the default one if needed.
    /// </summary>
    public static void Edit()
    {
        string path = FilePath();
        if (!Native.FileExists(path))
        {
            Native.CreateDirectoryW(path[..path.LastIndexOf('\\')], 0);
            string defaults = AppContext.BaseDirectory + "skocko.ini";
            if (Native.CopyFileW(defaults, path, 1) == 0)
            {
                Native.WriteFile(path, []);
            }
        }
        if (Native.Run($"notepad.exe \"{path}\"", wait: false) < 0)
        {
            throw new InvalidOperationException("Failed to start Notepad");
        }
    }
}
