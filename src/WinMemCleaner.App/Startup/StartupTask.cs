using System.Diagnostics;

namespace WinMemCleaner.App.Startup;

/// <summary>
/// Registers a logon task with highest privileges. A HKCU Run entry cannot start a requireAdministrator
/// program at logon (UAC would block it), so the Task Scheduler is used instead. Never throws.
/// </summary>
internal static class StartupTask
{
    public const string TaskName = "WinMemCleaner";
    public const string MinimizedArg = "--minimized";

    public static (bool Ok, string Message) SetEnabled(bool enabled)
    {
        try
        {
            if (enabled)
            {
                var exe = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exe))
                {
                    return (false, "無法取得程式路徑");
                }

                return Run("/Create", "/TN", TaskName, "/TR", $"\"{exe}\" {MinimizedArg}", "/SC", "ONLOGON", "/RL", "HIGHEST", "/F");
            }

            if (!Exists())
            {
                return (true, "工作不存在,無需移除");
            }

            return Run("/Delete", "/TN", TaskName, "/F");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static bool Exists()
    {
        try
        {
            return Run("/Query", "/TN", TaskName).Ok;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static (bool Ok, string Message) Run(params string[] args)
    {
        var info = new ProcessStartInfo("schtasks.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        using var process = Process.Start(info);
        if (process is null)
        {
            return (false, "無法啟動 schtasks.exe");
        }

        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(15_000))
        {
            try
            {
                process.Kill();
            }
            catch (Exception)
            {
                // Already exited.
            }

            return (false, "schtasks.exe 逾時");
        }

        var text = (process.ExitCode == 0 ? output.Result : error.Result).Trim();
        return (process.ExitCode == 0, text);
    }
}
