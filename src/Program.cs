using System.Runtime.InteropServices;
using Skocko;

// skocko                    run in the background (a second launch reloads the config)
// skocko --exit             stop the running instance
// skocko --config           open the config file in Notepad
// skocko --startup on|off   start at logon
// skocko --selftest         exit code 0 if the built-in checks pass
static class Program
{
    const string Usage = "Usage: skocko [--exit | --config | --startup on|off]";

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception e)
        {
            Log.Error(e.ToString());
            Native.Alert(e.Message);
            return 1;
        }
    }

    static int Run(string[] args)
    {
        switch (args.Length > 0 ? args[0] : null)
        {
            case null:
                break;
            case "--exit":
                Signal(Native.OpenEventW(2 /* EVENT_MODIFY_STATE */, 0, App.ExitEventName));
                return 0;
            case "--config":
                Config.Edit();
                return 0;
            case "--startup" when args.Length == 2 && args[1] is "on" or "off":
                Startup.Set(args[1] == "on", WindowList.IsElevated(Native.GetCurrentProcess()));
                return 0;
            case "--selftest":
                return SelfTest.Run();
            default:
                throw new ArgumentException(Usage);
        }

        Config config = Config.Load();
        Log.Init(config);

        // Held until the process ends
        Native.CreateMutexW(0, 1, "SkockoMutex");
        if (Marshal.GetLastPInvokeError() == 183 /* ERROR_ALREADY_EXISTS */)
        {
            // Another instance is running, signal it to reload config
            Signal(Native.CreateEventW(0, 0, 0, App.ReloadEventName));
            return 0;
        }

        App.Run(config);
        return 0;
    }

    static void Signal(nint handle)
    {
        if (handle == 0)
        {
            return;
        }

        Native.SetEvent(handle);
        Native.CloseHandle(handle);
    }
}
