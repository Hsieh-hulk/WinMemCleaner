using WinMemCleaner.Core.Models;

namespace WinMemCleaner.Core.Presentation;

public sealed record CleanPreset(string Name, CleanActions Actions);

public static class CleanPresets
{
    public const string CustomName = "自訂";

    public static readonly CleanPreset Light = new(
        "輕量", CleanActions.LowPriorityStandby | CleanActions.ModifiedPage | CleanActions.SystemFileCache);

    public static readonly CleanPreset Standard = new("標準", Light.Actions | CleanActions.Standby);

    public static readonly CleanPreset Deep = new("深度", CleanActions.All);

    public static readonly IReadOnlyList<CleanPreset> All = new[] { Light, Standard, Deep };

    /// <summary>The six single actions in display order.</summary>
    public static readonly IReadOnlyList<CleanActions> SingleActions = new[]
    {
        CleanActions.LowPriorityStandby,
        CleanActions.Standby,
        CleanActions.ModifiedPage,
        CleanActions.SystemFileCache,
        CleanActions.CombinedPage,
        CleanActions.ProcessWorkingSets,
    };

    public static CleanPreset? Match(CleanActions actions) => All.FirstOrDefault(p => p.Actions == actions);

    public static string MatchName(CleanActions actions) => Match(actions)?.Name ?? CustomName;

    public static string DisplayName(CleanActions action) => action switch
    {
        CleanActions.LowPriorityStandby => "Low-Priority Standby List",
        CleanActions.Standby => "Standby List",
        CleanActions.ModifiedPage => "Modified Page List",
        CleanActions.SystemFileCache => "System File Cache",
        CleanActions.CombinedPage => "Combined Page List",
        CleanActions.ProcessWorkingSets => "Process Working Sets",
        _ => action.ToString(),
    };
}
