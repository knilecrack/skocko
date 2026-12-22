namespace Skocko;

enum LogLevel { Off, Error, Warn, Info, Debug, Trace }

/// <summary>
/// Only in Debug builds: in Release every call to these, and the building of its message,
/// is left out by the compiler.
/// </summary>
static class Log
{
    static StreamWriter? s_file;
    static LogLevel s_level;

    /// <summary>
    /// Applies the log settings. Can be called again after the config is reloaded.
    /// Without a log path nothing is logged.
    /// </summary>
    [System.Diagnostics.Conditional("DEBUG")]
    public static void Init(Config config)
    {
        s_file?.Dispose();
        s_file = null;
        s_level = config.LogLevel;
        if (config.LogFile != null)
        {
            s_file = new StreamWriter(config.LogFile, append: true) { AutoFlush = true };
        }
    }

    [System.Diagnostics.Conditional("DEBUG")]
    public static void Error(string message) => Write(LogLevel.Error, message);

    [System.Diagnostics.Conditional("DEBUG")]
    public static void Info(string message) => Write(LogLevel.Info, message);

    [System.Diagnostics.Conditional("DEBUG")]
    public static void Debug(string message) => Write(LogLevel.Debug, message);

    static void Write(LogLevel level, string message)
    {
        if (s_file != null && level <= s_level)
        {
            s_file.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}");
        }
    }
}
