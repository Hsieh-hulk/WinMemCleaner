using System.Globalization;
using WinMemCleaner.Core.Models;

namespace WinMemCleaner.Core.Presentation;

/// <summary>Last finished clean, kept in memory only. <paramref name="At"/> is already in local time.</summary>
public sealed record LastCleanSummary(DateTimeOffset At, long FreedBytes);

public static class TrayTextFormatter
{
    /// <summary>NotifyIcon.Text accepts at most 127 characters.</summary>
    public const int MaxTooltipLength = 127;

    /// <summary>Rounded percentage clamped to 0-99 so it always fits a 16 px icon.</summary>
    public static string IconText(double usedPercent)
    {
        if (double.IsNaN(usedPercent))
        {
            return "0";
        }

        var rounded = (int)Math.Round(Math.Clamp(usedPercent, 0, 100), MidpointRounding.AwayFromZero);
        return Math.Min(rounded, 99).ToString(CultureInfo.InvariantCulture);
    }

    public static string Tooltip(MemorySnapshot snapshot, LastCleanSummary? lastClean)
    {
        var percent = (int)Math.Round(Math.Clamp(double.IsNaN(snapshot.UsedPercent) ? 0 : snapshot.UsedPercent, 0, 100),
            MidpointRounding.AwayFromZero);
        var last = lastClean is null
            ? "尚未清理"
            : $"{lastClean.At.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}(釋放 {ByteFormatter.Format(lastClean.FreedBytes)})";
        var text = $"記憶體使用率 {percent}%\n"
                   + $"可用 {ByteFormatter.Format(snapshot.AvailablePhysical)} / 總共 {ByteFormatter.Format(snapshot.TotalPhysical)}\n"
                   + $"上次清理:{last}";
        return text.Length <= MaxTooltipLength ? text : text[..MaxTooltipLength];
    }
}
