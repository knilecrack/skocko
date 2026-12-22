using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace Skok;

/// <summary>
/// Starts the app at logon: through the registry Run key normally, through a scheduled task
/// when running as administrator (the Run key can't start an elevated app).
/// </summary>
static class Startup
{
    const string TaskName = "Skok_StartupTask";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "Skok";

    public static void Set(bool enable, bool isAdmin)
    {
        bool taskExists = Schtasks("/query", "/tn", TaskName).ExitCode == 0;
        if (taskExists && !isAdmin)
        {
            throw new InvalidOperationException(
                "Startup was enabled as administrator. Run 'skok --startup off' as administrator first.");
        }

        using RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey);
        run.DeleteValue(RunName, throwOnMissingValue: false);
        if (taskExists)
        {
            Check(Schtasks("/delete", "/tn", TaskName, "/f"));
        }
        if (!enable) return;

        string exe = Environment.ProcessPath!;
        if (isAdmin) CreateTask(exe);
        else run.SetValue(RunName, exe);
    }

    static void CreateTask(string exe)
    {
        string time = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
        string author = SecurityElement.Escape($@"{Environment.UserDomainName}\{Environment.UserName}");
        string userId = WindowsIdentity.GetCurrent().User!.Value;
        string command = SecurityElement.Escape(exe.Contains(' ') ? $"\"{exe}\"" : exe);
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
        string xmlPath = Path.Combine(Path.GetTempPath(), "skok-task.xml");
        File.WriteAllText(xmlPath, xml, Encoding.Unicode);
        try
        {
            Check(Schtasks("/create", "/tn", TaskName, "/xml", xmlPath, "/f"));
        }
        finally
        {
            File.Delete(xmlPath);
        }
    }

    static (int ExitCode, string Error) Schtasks(params string[] args)
    {
        var info = new ProcessStartInfo("schtasks", args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        // Reads both streams while the process runs, so a full pipe can't block it
        ProcessTextOutput output = Process.RunAndCaptureText(info);
        return (output.ExitStatus.ExitCode, output.StandardError);
    }

    static void Check((int ExitCode, string Error) result)
    {
        if (result.ExitCode != 0) throw new InvalidOperationException($"schtasks failed, {result.Error}");
    }
}
