using WinMemCleaner.App.Logging;
using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Native;
using WinMemCleaner.Core.Presentation;
using WinMemCleaner.Core.Services;

namespace WinMemCleaner.App;

/// <summary>Composition root: owns Core services and the manual-clean runner. Events may fire on any thread.</summary>
internal sealed class AppHost : IDisposable
{
    private readonly AppLog _fileLog = new();
    private string? _lastPollError;
    private int _manualBusy;

    public AppHost()
    {
        Log = new OperationLog();
        Log.Added += _fileLog.Write;

        Api = new NativeMemoryApi();
        Cleaner = new MemoryCleaner(Api);
        Settings = new SettingsService();

        Log.Info("WinMemCleaner 啟動");
        var loaded = Settings.Load();
        if (!File.Exists(Settings.FilePath))
        {
            Log.Info("找不到設定檔,使用預設值");
        }
        else if (Settings.LastLoadError is { } error)
        {
            Log.Warning($"設定檔損毀,已回復預設值:{error}");
        }

        IsElevated = SafeIsElevated();
        Privileges = EnablePrivileges();

        Monitor = new MemoryMonitorService(Api, TimeSpan.FromMilliseconds(loaded.PollIntervalMs));
        Coordinator = new AutoCleanCoordinator(Monitor, Cleaner, loaded);
        Monitor.PollFailed += OnPollFailed;
        Monitor.SnapshotUpdated += _ => _lastPollError = null;
        Coordinator.CleanCompleted += OnCleanCompleted;
    }

    public OperationLog Log { get; }

    public INativeMemoryApi Api { get; }

    public MemoryCleaner Cleaner { get; }

    public SettingsService Settings { get; }

    public MemoryMonitorService Monitor { get; }

    public AutoCleanCoordinator Coordinator { get; }

    public bool IsElevated { get; }

    public IReadOnlyList<PrivilegeResult> Privileges { get; }

    public bool PrivilegesOk => Privileges.Count > 0 && Privileges.All(p => p.Success);

    /// <summary>Null until the first clean finishes. Not persisted.</summary>
    public LastCleanSummary? LastClean { get; private set; }

    public string LogFilePath => _fileLog.FilePath;

    public bool IsBusy => Volatile.Read(ref _manualBusy) != 0 || Coordinator.IsCleaning;

    /// <summary>Raised on a background thread after any clean (manual or automatic) finishes.</summary>
    public event Action<CleanTrigger, CleanResult>? CleanFinished;

    /// <summary>Raised when a manual clean could not run or threw. Argument is the message.</summary>
    public event Action<string>? CleanFailed;

    /// <summary>Raised on the calling (UI) thread after <see cref="ApplySettings"/>.</summary>
    public event Action<AppSettings>? SettingsApplied;

    public void Start() => Monitor.Start();

    /// <summary>Starts a manual clean on a worker thread. Returns false (with a log entry) if it cannot start.</summary>
    public bool StartManualClean()
    {
        if (!IsElevated)
        {
            const string message = "需要系統管理員權限才能清理記憶體,請以系統管理員身分重新啟動";
            Log.Error(message);
            CleanFailed?.Invoke(message);
            return false;
        }

        if (Interlocked.CompareExchange(ref _manualBusy, 1, 0) != 0)
        {
            Log.Warning("已有清理進行中,略過這次要求");
            return false;
        }

        Log.Info("開始手動清理");
        _ = Task.Run(() =>
        {
            try
            {
                Coordinator.CleanNow();
            }
            catch (Exception ex)
            {
                var message = $"清理失敗:{ex.Message}";
                Log.Error(message);
                CleanFailed?.Invoke(message);
            }
            finally
            {
                Volatile.Write(ref _manualBusy, 0);
            }
        });
        return true;
    }

    /// <summary>Persists and applies new settings. Call from the UI thread only.</summary>
    public void ApplySettings(AppSettings settings)
    {
        Settings.Update(settings);
        if (!Settings.Save())
        {
            Log.Error($"無法儲存設定:{Settings.LastSaveError}");
        }

        var current = Settings.Current;
        Coordinator.UpdateSettings(current);
        Monitor.SetInterval(TimeSpan.FromMilliseconds(current.PollIntervalMs));
        SettingsApplied?.Invoke(current);
    }

    /// <summary>Persists the main window geometry only; does not re-apply hotkeys, startup task or auto-clean.</summary>
    public void SaveWindow(WindowSettings window)
    {
        Settings.Update(Settings.Current with { Window = window });
        if (!Settings.Save())
        {
            Log.Error($"無法儲存視窗位置:{Settings.LastSaveError}");
        }
    }

    public void Dispose()
    {
        Monitor.Stop();
        Coordinator.CleanCompleted -= OnCleanCompleted;
        Monitor.PollFailed -= OnPollFailed;
        Coordinator.Dispose();
        Monitor.Dispose();
        Log.Info("WinMemCleaner 結束");
    }

    private bool SafeIsElevated()
    {
        try
        {
            var elevated = Api.IsElevated();
            if (elevated)
            {
                Log.Info("已具備系統管理員權限");
            }
            else
            {
                Log.Error("未以系統管理員權限執行:無法清理記憶體,請以系統管理員身分重新啟動");
            }

            return elevated;
        }
        catch (Exception ex)
        {
            Log.Error($"無法判斷權限:{ex.Message}");
            return false;
        }
    }

    private IReadOnlyList<PrivilegeResult> EnablePrivileges()
    {
        try
        {
            var results = Api.EnablePrivileges();
            foreach (var p in results)
            {
                if (p.Success)
                {
                    Log.Info($"提權成功:{p.Name}");
                }
                else
                {
                    Log.Error($"提權失敗:{p.Name}(Win32 錯誤 {p.Win32Error})");
                }
            }

            return results;
        }
        catch (Exception ex)
        {
            Log.Error($"提權時發生例外:{ex.Message}");
            return Array.Empty<PrivilegeResult>();
        }
    }

    private void OnPollFailed(Exception ex)
    {
        // Log once per distinct error so a persistent failure cannot flood the log every second.
        if (_lastPollError == ex.Message)
        {
            return;
        }

        _lastPollError = ex.Message;
        Log.Warning($"讀取記憶體狀態失敗:{ex.Message}");
    }

    private void OnCleanCompleted(CleanTrigger trigger, CleanResult result)
    {
        LastClean = new LastCleanSummary(DateTimeOffset.Now, result.FreedBytes);
        var label = trigger switch
        {
            CleanTrigger.Manual => "手動",
            CleanTrigger.Threshold => "閾值自動",
            _ => "定時自動",
        };
        Log.Add(
            result.AllSucceeded ? LogLevel.Info : LogLevel.Warning,
            $"{label}清理完成:{CleanResultFormatter.Summary(result)}");
        foreach (var step in result.Steps.Where(s => !s.Result.Success))
        {
            Log.Warning(CleanResultFormatter.StepLine(step));
        }

        CleanFinished?.Invoke(trigger, result);
    }
}
