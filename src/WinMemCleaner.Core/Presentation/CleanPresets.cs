using WinMemCleaner.Core.Models;

namespace WinMemCleaner.Core.Presentation;

public sealed record CleanPreset(string Name, CleanActions Actions);

/// <summary>User-facing explanation of one clean action: what it touches and what it costs.</summary>
public sealed record CleanActionInfo(string Scope, string Impact);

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

    public static CleanActionInfo Describe(CleanActions action) => action switch
    {
        CleanActions.LowPriorityStandby => new(
            "Standby 快取中優先權最低的頁面(最久沒被使用的檔案快取)。",
            "影響最小,幾乎無感,最安全。"),
        CleanActions.Standby => new(
            "全部 Standby 快取(已讀入記憶體、可隨時回收的檔案與程式內容)。",
            "可用記憶體增加較多;之後開程式、讀檔需重新讀磁碟,短時間內較慢。"),
        CleanActions.ModifiedPage => new(
            "已修改但尚未寫回磁碟的頁面,寫回後移到 Standby。",
            "清理當下有磁碟寫入,編譯或載入資源時可能短暫變慢;資料不會遺失。"),
        CleanActions.SystemFileCache => new(
            "Windows 檔案系統快取。",
            "之後存取檔案需重新讀磁碟,瞬間的檔案操作會稍慢。"),
        CleanActions.CombinedPage => new(
            "合併內容相同的記憶體頁面,重複的只保留一份。",
            "清理當下 CPU 短暫上升;釋放量通常很小。"),
        CleanActions.ProcessWorkingSets => new(
            "所有程序的 Working Set 換出到分頁檔(System、Registry、dwm.exe、explorer.exe 與排除清單除外)。",
            "影響最大;程式再次使用時需從分頁檔載回,切換視窗可能卡頓。不建議用於自動清理。"),
        _ => new(string.Empty, string.Empty),
    };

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
