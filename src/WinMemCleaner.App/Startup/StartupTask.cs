using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using WinMemCleaner.Core.Services;

namespace WinMemCleaner.App.Startup;

/// <summary>
/// Registers a logon task with highest privileges. A HKCU Run entry cannot start a requireAdministrator
/// program at logon (UAC would block it), so the Task Scheduler is used instead. The task is imported from XML
/// (see <see cref="StartupTaskDefinition"/>) so it has no 72-hour limit and no battery restriction. Never throws.
/// </summary>
internal static class StartupTask
{
    public const string TaskName = "WinMemCleaner";
    public const string MinimizedArg = StartupTaskDefinition.MinimizedArgument;

    public static (bool Ok, string Message) SetEnabled(bool enabled)
    {
        try
        {
            return enabled ? Create() : Delete();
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

    /// <summary>
    /// Makes the scheduled task match the setting: creates or re-creates it when missing or pointing at another
    /// path, removes it when the setting is off. Blocking (spawns schtasks): call from a background thread.
    /// Returns a log line, or null when nothing needed to change. Never throws.
    /// </summary>
    public static (bool Ok, string? Message) Reconcile(bool wanted)
    {
        try
        {
            var query = Run("/Query", "/TN", TaskName, "/XML");
            var exe = Environment.ProcessPath;
            if (wanted && string.IsNullOrEmpty(exe))
            {
                return (false, "無法取得程式路徑,略過開機啟動對帳");
            }

            switch (StartupTaskDefinition.Decide(wanted, query.Ok, query.Message, exe ?? string.Empty))
            {
                case StartupReconcileAction.Remove:
                    var removed = Delete();
                    return (removed.Ok, removed.Ok ? "開機啟動已關閉,已移除殘留的排程工作" : $"移除殘留排程工作失敗:{removed.Message}");
                case StartupReconcileAction.CreateMissing:
                case StartupReconcileAction.CreateDrifted:
                    var created = Create();
                    var reason = query.Ok ? "排程工作路徑與目前程式不符" : "排程工作不存在";
                    return (created.Ok, created.Ok ? $"{reason},已重新建立開機啟動工作" : $"{reason},重新建立失敗:{created.Message}");
                default:
                    return (true, null);
            }
        }
        catch (Exception ex)
        {
            return (false, $"開機啟動對帳失敗:{ex.Message}");
        }
    }

    private static (bool Ok, string Message) Create()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
        {
            return (false, "無法取得程式路徑");
        }

        var xml = StartupTaskDefinition.BuildXml(exe, WindowsIdentity.GetCurrent().Name);
        var temp = Path.Combine(Path.GetTempPath(), $"WinMemCleaner-task-{Environment.ProcessId}.xml");
        try
        {
            File.WriteAllText(temp, xml, Encoding.Unicode);
            return Run("/Create", "/TN", TaskName, "/XML", temp, "/F");
        }
        finally
        {
            try
            {
                File.Delete(temp);
            }
            catch (IOException)
            {
                // Best effort: the temp file holds no secrets.
            }
        }
    }

    private static (bool Ok, string Message) Delete()
    {
        if (!Exists())
        {
            return (true, "工作不存在,無需移除");
        }

        return Run("/Delete", "/TN", TaskName, "/F");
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
