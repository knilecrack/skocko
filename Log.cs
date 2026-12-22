namespace WindowSwitcher;

enum LogLevel { Off, Error, Warn, Info, Debug, Trace }

static class Log
{
    static StreamWriter? s_file;
    static LogLevel s_level;

    /// Applies the log settings. Can be called again after the config is reloaded.
    /// Without a log path nothing is logged.
    public static void Init(Config config)
    {
        s_file?.Dispose();
        s_file = null;
        s_level = config.LogLevel;
        if (config.LogFile != null)
            s_file = new StreamWriter(config.LogFile, append: true) { AutoFlush = true };
    }

    public static void Error(string message) => Write(LogLevel.Error, message);
    public static void Info(string message) => Write(LogLevel.Info, message);
    public static void Debug(string message) => Write(LogLevel.Debug, message);

    static void Write(LogLevel level, string message)
    {
        if (s_file != null && level <= s_level)
            s_file.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}");
    }
}
