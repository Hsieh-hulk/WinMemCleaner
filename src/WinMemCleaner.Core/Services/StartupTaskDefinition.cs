using System.Xml.Linq;

namespace WinMemCleaner.Core.Services;

public enum StartupReconcileAction
{
    None,
    Remove,
    CreateMissing,
    CreateDrifted,
}

/// <summary>
/// Pure helpers for the logon scheduled task (no Win32, no process calls). The task is imported from XML because
/// <c>schtasks /Create</c> flags cannot clear the default 72-hour execution limit or the battery restrictions,
/// which would kill a resident tray app after three days or keep it from starting on battery.
/// </summary>
public static class StartupTaskDefinition
{
    public const string MinimizedArgument = "--minimized";

    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    public static string BuildXml(string exePath, string userId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        var task = new XElement(
            Ns + "Task",
            new XAttribute("version", "1.4"),
            new XElement(
                Ns + "Triggers",
                new XElement(Ns + "LogonTrigger", new XElement(Ns + "Enabled", "true"), new XElement(Ns + "UserId", userId))),
            new XElement(
                Ns + "Principals",
                new XElement(
                    Ns + "Principal",
                    new XAttribute("id", "Author"),
                    new XElement(Ns + "UserId", userId),
                    new XElement(Ns + "LogonType", "InteractiveToken"),
                    new XElement(Ns + "RunLevel", "HighestAvailable"))),
            new XElement(
                Ns + "Settings",
                new XElement(Ns + "MultipleInstancesPolicy", "IgnoreNew"),
                new XElement(Ns + "DisallowStartIfOnBatteries", "false"),
                new XElement(Ns + "StopIfGoingOnBatteries", "false"),
                new XElement(Ns + "AllowHardTerminate", "true"),
                new XElement(Ns + "StartWhenAvailable", "false"),
                new XElement(Ns + "ExecutionTimeLimit", "PT0S"),
                new XElement(Ns + "Enabled", "true")),
            new XElement(
                Ns + "Actions",
                new XAttribute("Context", "Author"),
                new XElement(
                    Ns + "Exec",
                    new XElement(Ns + "Command", exePath),
                    new XElement(Ns + "Arguments", MinimizedArgument))));

        return new XDocument(new XDeclaration("1.0", "utf-16", null), task).ToString();
    }

    /// <summary>Extracts the executable path of the first action. Returns false for malformed or unrelated XML.</summary>
    public static bool TryGetCommand(string? xml, out string command)
    {
        command = string.Empty;
        if (string.IsNullOrWhiteSpace(xml))
        {
            return false;
        }

        try
        {
            var value = XDocument.Parse(xml).Descendants(Ns + "Exec").Elements(Ns + "Command").FirstOrDefault()?.Value.Trim();
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            command = value.Trim('"');
            return true;
        }
        catch (System.Xml.XmlException)
        {
            return false;
        }
    }

    /// <summary>
    /// Decides what startup reconciliation must do. <paramref name="taskXml"/> is the exported XML of the existing
    /// task (null or empty when the task does not exist).
    /// </summary>
    public static StartupReconcileAction Decide(bool wanted, bool taskExists, string? taskXml, string exePath)
    {
        if (!wanted)
        {
            return taskExists ? StartupReconcileAction.Remove : StartupReconcileAction.None;
        }

        if (!taskExists)
        {
            return StartupReconcileAction.CreateMissing;
        }

        return TryGetCommand(taskXml, out var command) && SamePath(command, exePath)
            ? StartupReconcileAction.None
            : StartupReconcileAction.CreateDrifted;
    }

    /// <summary>Case-insensitive comparison of two executable paths after full-path normalization.</summary>
    public static bool SamePath(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
