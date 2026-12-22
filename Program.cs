using WindowSwitcher;

// window-switcher                    run in the background (a second launch reloads the config)
// window-switcher --exit             stop the running instance
// window-switcher --config           open the config file in Notepad
// window-switcher --startup on|off   start at logon
// window-switcher --selftest         exit code 0 if the built-in checks pass
static class Program
{
    const string Usage = "Usage: window-switcher [--exit | --config | --startup on|off]";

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
                if (EventWaitHandle.TryOpenExisting(App.ExitEventName, out EventWaitHandle? exit)) exit.Set();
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

        using var mutex = new Mutex(true, "WindowSwitcherMutex", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            // Another instance is running, signal it to reload config
            using var reload = new EventWaitHandle(false, EventResetMode.AutoReset, App.ReloadEventName);
            reload.Set();
            return 0;
        }

        App.Run(config);
        return 0;
    }
}
