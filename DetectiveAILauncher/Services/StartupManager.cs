using System.Diagnostics;

namespace DetectiveAILauncher.Services;

public class StartupManager
{
    private const string TaskName = "DetectiveAILauncher_Startup";
    private readonly AppSettings _settings;
    private readonly LogService _log;

    public StartupManager(AppSettings settings, LogService log)
    {
        _settings = settings;
        _log = log;
    }

    /// <summary>
    /// Returns true if the run-at-login scheduled task exists. Alias for UI binding.
    /// </summary>
    public bool IsRunAtLoginEnabled() => IsTaskInstalled();

    /// <summary>
    /// Returns true if the run-at-login scheduled task exists.
    /// </summary>
    public bool IsTaskInstalled()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "schtasks",
                Arguments = $"/Query /TN \"{TaskName}\" /FO LIST /V",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            var output = p.StandardOutput.ReadToEnd();
            var err = p.StandardError.ReadToEnd();
            p.WaitForExit(5000);
            if (p.ExitCode != 0 && !string.IsNullOrEmpty(err))
                _log.LogApp("schtasks /Query: " + err.Trim(), true);
            return p.ExitCode == 0 && output.Contains(TaskName);
        }
        catch (Exception ex)
        {
            _log.LogApp("IsTaskInstalled error: " + ex.Message, true);
            return false;
        }
    }

    /// <summary>
    /// Create a scheduled task to run the app at user logon. Path with spaces is quoted correctly for /TR.
    /// </summary>
    public bool CreateTaskAtLogon()
    {
        var exePath = GetAppExePath();
        if (string.IsNullOrEmpty(exePath))
        {
            _log.LogApp("CreateTaskAtLogon: could not get app exe path.", true);
            return false;
        }
        // schtasks /TR must wrap the program path in quotes when it contains spaces: /TR "\"C:\Path To\App.exe\""
        var trArg = "\"\\\"" + exePath + "\\\"\"";
        var args = $"/Create /TN \"{TaskName}\" /TR {trArg} /SC ONLOGON /RL HIGHEST /F";
        return RunSchTasks(args, "CreateTaskAtLogon");
    }

    /// <summary>
    /// Remove the run-at-login scheduled task.
    /// </summary>
    public bool RemoveTask()
    {
        return RunSchTasks($"/Delete /TN \"{TaskName}\" /F", "RemoveTask");
    }

    /// <summary>
    /// Enable or disable run at login. Uses CreateTaskAtLogon / RemoveTask and logs to LogService.
    /// </summary>
    public void SetRunAtLogin(bool enable)
    {
        if (enable)
        {
            if (CreateTaskAtLogon())
                _log.LogApp("Run at login enabled (scheduled task created).");
            else
                _log.LogApp("Failed to create run-at-login task. Check Logs.", true);
        }
        else
        {
            if (RemoveTask())
                _log.LogApp("Run at login disabled (scheduled task removed).");
            else
                _log.LogApp("Failed to remove run-at-login task. It may not exist.", true);
        }
    }

    private bool RunSchTasks(string args, string operation)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "schtasks",
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var p = Process.Start(psi);
            if (p == null)
            {
                _log.LogApp(operation + ": failed to start schtasks.", true);
                return false;
            }
            var outStr = p.StandardOutput.ReadToEnd();
            var errStr = p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            if (!string.IsNullOrWhiteSpace(outStr))
                _log.LogApp("schtasks " + operation + " stdout: " + outStr.Trim());
            if (!string.IsNullOrWhiteSpace(errStr))
                _log.LogApp("schtasks " + operation + " stderr: " + errStr.Trim(), p.ExitCode != 0);
            if (p.ExitCode != 0)
            {
                _log.LogApp(operation + " failed with exit code " + p.ExitCode, true);
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            _log.LogApp(operation + " error: " + ex.Message, true);
            return false;
        }
    }

    private static string? GetAppExePath()
    {
        try
        {
            return Process.GetCurrentProcess().MainModule?.FileName;
        }
        catch
        {
            return Environment.ProcessPath ?? System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DetectiveAILauncher.exe");
        }
    }
}
