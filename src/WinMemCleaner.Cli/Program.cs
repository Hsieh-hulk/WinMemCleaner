using System.Text;
using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Native;
using WinMemCleaner.Core.Services;

const int ExitOk = 0;
const int ExitPartial = 1;
const int ExitUsage = 2;

Console.OutputEncoding = Encoding.UTF8;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("WinMemCleaner 只支援 Windows。");
    return ExitUsage;
}

var command = args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal) ? args[0].ToLowerInvariant() : "status";
if (command is "help" || args.Contains("--help"))
{
    PrintUsage();
    return ExitOk;
}

if (command is not ("status" or "list-targets" or "clean"))
{
    Console.Error.WriteLine($"未知指令: {command}");
    PrintUsage();
    return ExitUsage;
}

var excluded = (GetOption("--exclude") ?? string.Empty)
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

INativeMemoryApi api = new NativeMemoryApi();
var cleaner = new MemoryCleaner(api);

var elevated = api.IsElevated();
Console.WriteLine($"OS: {Environment.OSVersion}  |  系統管理員權限: {(elevated ? "是" : "否")}");

if (command == "status")
{
    PrintSnapshot("目前記憶體狀態", api.GetMemorySnapshot());
    return ExitOk;
}

if (command == "list-targets")
{
    PrintTargets(cleaner, excluded);
    return ExitOk;
}

// clean
if (!elevated)
{
    Console.Error.WriteLine("錯誤: 清理需要系統管理員權限,請改用系統管理員終端機執行。");
    return ExitUsage;
}

var actionsArg = GetOption("--actions");
if (!TryParseActions(actionsArg, out var actions))
{
    Console.Error.WriteLine("錯誤: 請以 --actions 指定清理項目 (lowpriority,standby,modified,filecache,combined,workingsets,all)。");
    return ExitUsage;
}

Console.WriteLine($"預計執行: {actions}");
if (actions.HasFlag(CleanActions.ProcessWorkingSets))
{
    PrintTargets(cleaner, excluded);
}

if (args.Contains("--dry-run"))
{
    Console.WriteLine("[dry-run] 未執行任何清理。");
    return ExitOk;
}

if (!args.Contains("--yes"))
{
    Console.Write("確定要執行清理嗎? (y/N) ");
    if (!string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
    {
        Console.WriteLine("已取消。");
        return ExitOk;
    }
}

Console.WriteLine();
Console.WriteLine("提權結果:");
foreach (var privilege in api.EnablePrivileges())
{
    Console.WriteLine($"  {privilege.Name}: {(privilege.Success ? "成功" : "失敗")} (Win32 error {privilege.Win32Error})");
}

var result = cleaner.Clean(new CleanOptions(actions, excluded));

Console.WriteLine();
Console.WriteLine("清理結果:");
foreach (var step in result.Steps)
{
    var code = step.Result.Code < 0 ? $"0x{step.Result.Code:X8}" : step.Result.Code.ToString();
    var detail = step.Action == CleanActions.ProcessWorkingSets
        ? $"  處理 {step.Processed} / 失敗 {step.Failed} / 排除 {step.Excluded?.Count ?? 0}"
        : string.Empty;
    var message = step.Result.Message is { Length: > 0 } m ? $"  ({m})" : string.Empty;
    Console.WriteLine($"  {step.Action,-20} {(step.Result.Success ? "OK  " : "FAIL")} code={code}{detail}{message}");
}

Console.WriteLine();
PrintSnapshot("清理前", result.Before);
PrintSnapshot("清理後", result.After);
Console.WriteLine($"淨釋放: {FormatBytes(result.FreedBytes)}  |  耗時: {result.Elapsed.TotalSeconds:F2} 秒");

return result.AllSucceeded ? ExitOk : ExitPartial;

string? GetOption(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

static bool TryParseActions(string? text, out CleanActions actions)
{
    actions = CleanActions.None;
    if (string.IsNullOrWhiteSpace(text))
    {
        return false;
    }

    foreach (var token in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        var parsed = token.ToLowerInvariant() switch
        {
            "lowpriority" => CleanActions.LowPriorityStandby,
            "standby" => CleanActions.Standby,
            "modified" => CleanActions.ModifiedPage,
            "filecache" => CleanActions.SystemFileCache,
            "combined" => CleanActions.CombinedPage,
            "workingsets" => CleanActions.ProcessWorkingSets,
            "all" => CleanActions.All,
            _ => CleanActions.None,
        };
        if (parsed == CleanActions.None)
        {
            return false;
        }

        actions |= parsed;
    }

    return true;
}

static void PrintTargets(MemoryCleaner cleaner, IReadOnlyCollection<string> userExclusions)
{
    var (targets, skipped) = cleaner.GetWorkingSetTargets(userExclusions);
    Console.WriteLine($"Working Set 目標: {targets.Count} 個程序;排除: {skipped.Count} 個");
    Console.WriteLine($"  排除名單: {string.Join(", ", skipped.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order())}");
}

static void PrintSnapshot(string title, MemorySnapshot s)
{
    Console.WriteLine($"[{title}]");
    Console.WriteLine($"  實體記憶體: 總量 {FormatBytes(s.TotalPhysical)} | 可用 {FormatBytes(s.AvailablePhysical)} | 使用率 {s.UsedPercent:F1}%");
    Console.WriteLine($"  分頁檔:     總量 {FormatBytes(s.TotalPageFile)} | 可用 {FormatBytes(s.AvailablePageFile)}");
    Console.WriteLine($"  系統快取:   {FormatBytes(s.SystemCacheBytes)} | Standby: {(s.StandbyBytes is { } b ? FormatBytes(b) : "N/A (M2)")}");
}

static string FormatBytes(long bytes)
{
    var sign = bytes < 0 ? "-" : string.Empty;
    var value = Math.Abs((double)bytes);
    string[] units = { "B", "KB", "MB", "GB", "TB" };
    var unit = 0;
    while (value >= 1024 && unit < units.Length - 1)
    {
        value /= 1024;
        unit++;
    }

    return $"{sign}{value:F1} {units[unit]}";
}

static void PrintUsage()
{
    Console.WriteLine("""
        用法:
          status                      唯讀,顯示記憶體狀態 (預設)
          list-targets [--exclude a,b]  列出 Working Set 目標與排除程序
          clean --actions <list> [--exclude a,b] [--dry-run] [--yes]
        actions: lowpriority,standby,modified,filecache,combined,workingsets,all
        exit code: 0 成功 / 1 部分失敗 / 2 權限不足或參數錯誤
        """);
}
