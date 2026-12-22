using System.Runtime.InteropServices;
using static Skocko.Native;

namespace Skocko;

/// <summary>
/// Starts the app at logon: through the registry Run key normally, through a scheduled task
/// when running as administrator (the Run key can't start an elevated app).
/// </summary>
static unsafe class Startup
{
    const string TaskName = "Skocko_StartupTask";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "Skocko";

    public static void Set(bool enable, bool isAdmin)
    {
        bool taskExists = Schtasks($"/query /tn {TaskName}") == 0;
        if (taskExists && !isAdmin)
        {
            throw new InvalidOperationException(
                "Startup was enabled as administrator. Run 'skocko --startup off' as administrator first.");
        }

        RegDeleteKeyValueW(HKCU, RunKey, RunName);
        if (taskExists)
        {
            Check(Schtasks($"/delete /tn {TaskName} /f"));
        }
        if (!enable)
        {
            return;
        }

        string exe = Environment.ProcessPath!;
        if (isAdmin)
        {
            CreateTask(exe);
        }
        else
        {
            fixed (char* value = exe)
            {
                if (RegSetKeyValueW(HKCU, RunKey, RunName, 1 /* REG_SZ */, value, (uint)(exe.Length + 1) * 2) != 0)
                {
                    throw new InvalidOperationException("Failed to write the Run registry key");
                }
            }
        }
    }

    static void CreateTask(string exe)
    {
        // The task is active from this date on. Any date in the past does, and a fixed one needs
        // no clock or date formatting.
        const string time = "2020-01-01T00:00:00";
        string author = Escape($@"{Environment.UserDomainName}\{Environment.UserName}");
        string userId = CurrentUserSid();
        string command = Escape(exe.Contains(' ') ? $"\"{exe}\"" : exe);
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Date>{time}</Date>
                <Author>{author}</Author>
                <URI>\{TaskName}</URI>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <StartBoundary>{time}</StartBoundary>
                  <Enabled>true</Enabled>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{userId}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>true</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings>
                  <StopOnIdleEnd>true</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <WakeToRun>false</WakeToRun>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{command}</Command>
                </Exec>
              </Actions>
            </Task>
            """;
        string xmlPath = Environment.GetEnvironmentVariable("TEMP") + @"\skocko-task.xml";
        // UTF-16 with a byte order mark, which is how a string sits in memory anyway
        if (!WriteFile(xmlPath, MemoryMarshal.AsBytes(("\uFEFF" + xml).AsSpan())))
        {
            throw new InvalidOperationException("Failed to write the task file");
        }
        try
        {
            Check(Schtasks($"/create /tn {TaskName} /xml \"{xmlPath}\" /f"));
        }
        finally
        {
            DeleteFileW(xmlPath);
        }
    }

    /// <summary>
    /// Runs schtasks and returns its exit code.
    /// </summary>
    static int Schtasks(string arguments) => Run("schtasks " + arguments, wait: true);

    static void Check(int exitCode)
    {
        if (exitCode != 0)
        {
            throw new InvalidOperationException("schtasks failed");
        }
    }

    /// <summary>
    /// Escapes text for use in XML.
    /// </summary>
    static string Escape(string text) => text
        .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
        .Replace("\"", "&quot;").Replace("'", "&apos;");
}
