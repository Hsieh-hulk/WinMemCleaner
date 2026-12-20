using System.Globalization;
using WinMemCleaner.Core.Models;

namespace WinMemCleaner.Core.Presentation;

public static class CleanResultFormatter
{
    /// <summary>Smaller Standby changes are normal background noise and are not mentioned.</summary>
    public const long StandbyNoteMinBytes = 64L << 20;

    public static string Summary(CleanResult result)
    {
        var ok = result.Steps.Count(s => s.Result.Success);
        var text = $"淨釋放 {ByteFormatter.Format(result.FreedBytes)} · "
                   + $"{result.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)} 秒 · "
                   + $"{ok}/{result.Steps.Count} 項成功";
        return result.StandbyClearedBytes is { } standby && standby >= StandbyNoteMinBytes
            ? $"{text} · 另清除 Standby {ByteFormatter.Format(standby)}"
            : text;
    }

    public static string StepLine(CleanStepResult step)
    {
        var name = CleanPresets.DisplayName(step.Action);
        var status = step.Result.Success
            ? "成功"
            : $"失敗(代碼 {step.Result.Code}{(string.IsNullOrEmpty(step.Result.Message) ? string.Empty : $",{step.Result.Message}")})";
        if (step.Action != CleanActions.ProcessWorkingSets)
        {
            return $"{name}:{status}";
        }

        return $"{name}:{status}(已處理 {step.Processed}、失敗 {step.Failed}、排除 {step.Excluded?.Count ?? 0})";
    }
}
