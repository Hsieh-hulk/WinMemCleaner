using Microsoft.Win32;
using WinMemCleaner.App.Hotkeys;
using WinMemCleaner.App.Startup;
using WinMemCleaner.App.Tray;
using WinMemCleaner.App.Views;
using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Presentation;

namespace WinMemCleaner.App;

/// <summary>Owns the tray icon, windows, hotkey and power events. Everything here runs on the UI thread unless noted.</summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly AppHost _host;
    private readonly UiDispatcher _dispatcher = new();
    private readonly NotifyIcon _notifyIcon = new();
    private readonly TrayIconRenderer _renderer;
    private readonly MainForm _mainForm;
    private readonly HotkeyWindow _hotkeyWindow = new();
    private readonly LatestValuePoster<MemorySnapshot> _snapshotPoster;
    private readonly ToolStripMenuItem _cleanItem = new("立即清理");
    private readonly ToolStripMenuItem _modeMenu = new("常用清理模式");
    private readonly ToolStripMenuItem _autoItem = new("自動清理") { CheckOnClick = false };
    private readonly RegisteredWaitHandle? _showWait;
    private string? _appliedHotkey;
    private bool? _appliedStartup;
    private string? _lastTooltip;
    private bool _exiting;
    private bool _settingsOpen;

    public TrayApplicationContext(AppHost host, bool startMinimized, EventWaitHandle? showEvent)
    {
        _host = host;
        _renderer = new TrayIconRenderer(_notifyIcon);
        _snapshotPoster = new LatestValuePoster<MemorySnapshot>(_dispatcher, OnSnapshot);

        _mainForm = new MainForm(host);
        _mainForm.CleanRequested += RequestClean;
        _mainForm.SettingsRequested += ShowSettings;
        _mainForm.FormClosing += OnMainFormClosing;
        _mainForm.Resize += OnMainFormResize;

        BuildMenu();
        _renderer.Update(0);
        _notifyIcon.Text = "WinMemCleaner";
        _notifyIcon.DoubleClick += (_, _) => ShowMainWindow();
        _notifyIcon.Visible = true;

        host.Monitor.SnapshotUpdated += _snapshotPoster.Post;
        host.CleanFinished += OnCleanFinished;
        host.CleanFailed += OnCleanFailed;
        host.SettingsApplied += OnSettingsApplied;
        host.Log.Added += OnLogAdded;
        _hotkeyWindow.HotkeyPressed += OnHotkeyPressed;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        if (showEvent is not null)
        {
            _showWait = ThreadPool.RegisterWaitForSingleObject(
                showEvent, (_, _) => _dispatcher.Post(ShowMainWindow), null, Timeout.Infinite, executeOnlyOnce: false);
        }

        ApplyHotkeyAndStartup(host.Settings.Current, firstRun: true);

        if (!startMinimized)
        {
            ShowMainWindow();
        }

        if (!host.IsElevated)
        {
            _notifyIcon.ShowBalloonTip(5000, "WinMemCleaner", "未以系統管理員權限執行,無法清理記憶體。", ToolTipIcon.Error);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _exiting = true;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            _showWait?.Unregister(null);
            _host.Monitor.SnapshotUpdated -= _snapshotPoster.Post;
            _host.CleanFinished -= OnCleanFinished;
            _host.CleanFailed -= OnCleanFailed;
            _host.SettingsApplied -= OnSettingsApplied;
            _host.Log.Added -= OnLogAdded;
            _hotkeyWindow.Dispose();
            _renderer.Dispose();
            _notifyIcon.ContextMenuStrip?.Dispose();
            _notifyIcon.Dispose();
            _mainForm.Dispose();
            _dispatcher.Dispose();
        }

        base.Dispose(disposing);
    }

    private void BuildMenu()
    {
        var menu = new ContextMenuStrip();
        _cleanItem.Click += (_, _) => RequestClean();
        foreach (var preset in CleanPresets.All)
        {
            var item = new ToolStripMenuItem(preset.Name) { Tag = preset };
            item.Click += (_, _) => SetMode(preset);
            _modeMenu.DropDownItems.Add(item);
        }

        _autoItem.Click += (_, _) =>
        {
            var current = _host.Settings.Current;
            _host.ApplySettings(current with { AutoClean = current.AutoClean with { Enabled = !current.AutoClean.Enabled } });
        };

        var openMain = new ToolStripMenuItem("開啟主視窗");
        openMain.Click += (_, _) => ShowMainWindow();
        var openSettings = new ToolStripMenuItem("開啟設定");
        openSettings.Click += (_, _) => ShowSettings();
        var exit = new ToolStripMenuItem("離開");
        exit.Click += (_, _) => ExitApplication();

        menu.Items.AddRange(new ToolStripItem[]
        {
            _cleanItem, _modeMenu, _autoItem, new ToolStripSeparator(), openMain, openSettings, new ToolStripSeparator(), exit,
        });
        menu.Opening += (_, _) => RefreshMenu();
        _notifyIcon.ContextMenuStrip = menu;
    }

    private void RefreshMenu()
    {
        var settings = _host.Settings.Current;
        _cleanItem.Enabled = _host.IsElevated && !_host.IsBusy;
        _autoItem.Checked = settings.AutoClean.Enabled;
        foreach (ToolStripMenuItem item in _modeMenu.DropDownItems)
        {
            item.Checked = item.Tag is CleanPreset p && p.Actions == settings.CleanActions;
        }
    }

    private void SetMode(CleanPreset preset)
    {
        _host.ApplySettings(_host.Settings.Current with { CleanActions = preset.Actions });
        _host.Log.Info($"清理模式切換為「{preset.Name}」");
    }

    private void RequestClean()
    {
        if (_host.StartManualClean())
        {
            _mainForm.SetBusy(true);
        }
    }

    private void ShowMainWindow()
    {
        if (_exiting)
        {
            return;
        }

        _mainForm.LoadFromSettings();
        if (!_mainForm.Visible)
        {
            _mainForm.Show();
        }

        if (_mainForm.WindowState == FormWindowState.Minimized)
        {
            _mainForm.WindowState = FormWindowState.Normal;
        }

        _mainForm.Activate();
    }

    private void ShowSettings()
    {
        if (_settingsOpen)
        {
            return;
        }

        _settingsOpen = true;
        try
        {
            using var dialog = new SettingsForm(_host.Settings.Current);
            var owner = _mainForm.Visible ? _mainForm : null;
            var result = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
            if (result == DialogResult.OK)
            {
                _host.ApplySettings(dialog.Result);
                _host.Log.Info("設定已儲存");
            }
        }
        finally
        {
            _settingsOpen = false;
        }
    }

    private void ExitApplication()
    {
        _exiting = true;
        _notifyIcon.Visible = false;
        ExitThread();
    }

    private void OnMainFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_exiting || e.CloseReason != CloseReason.UserClosing)
        {
            return;
        }

        if (_host.Settings.Current.General.MinimizeToTray)
        {
            e.Cancel = true;
            _mainForm.Hide();
        }
        else
        {
            ExitApplication();
        }
    }

    private void OnMainFormResize(object? sender, EventArgs e)
    {
        if (_mainForm.WindowState == FormWindowState.Minimized && _host.Settings.Current.General.MinimizeToTray)
        {
            _mainForm.Hide();
            _mainForm.WindowState = FormWindowState.Normal;
        }
    }

    // UI thread (via LatestValuePoster).
    private void OnSnapshot(MemorySnapshot snapshot)
    {
        _renderer.Update(snapshot.UsedPercent);
        UpdateTooltip(snapshot);
        if (_mainForm.Visible)
        {
            _mainForm.UpdateSnapshot(snapshot);
        }
    }

    private void UpdateTooltip(MemorySnapshot snapshot)
    {
        var tooltip = TrayTextFormatter.Tooltip(snapshot, _host.LastClean);
        if (tooltip != _lastTooltip)
        {
            _lastTooltip = tooltip;
            _notifyIcon.Text = tooltip;
        }
    }

    // Background thread.
    private void OnCleanFinished(CleanTrigger trigger, CleanResult result) => _dispatcher.Post(() =>
    {
        _mainForm.ShowCleanResult(result);
        _mainForm.SetBusy(_host.IsBusy);
        if (_host.Monitor.LatestSnapshot is { } snapshot)
        {
            UpdateTooltip(snapshot);
        }

        if (!_mainForm.Visible)
        {
            _notifyIcon.ShowBalloonTip(
                3000,
                result.AllSucceeded ? "清理完成" : "清理完成(部分失敗)",
                CleanResultFormatter.Summary(result),
                result.AllSucceeded ? ToolTipIcon.Info : ToolTipIcon.Warning);
        }
    });

    // Background thread.
    private void OnCleanFailed(string message) => _dispatcher.Post(() =>
    {
        _mainForm.SetBusy(_host.IsBusy);
        _notifyIcon.ShowBalloonTip(5000, "清理失敗", message, ToolTipIcon.Error);
    });

    // Any thread.
    private void OnLogAdded(LogEntry entry) => _dispatcher.Post(() => _mainForm.AppendLog(entry));

    private void OnHotkeyPressed() => RequestClean();

    private void OnSettingsApplied(AppSettings settings)
    {
        ApplyHotkeyAndStartup(settings, firstRun: false);
        _mainForm.LoadFromSettings();
    }

    private void ApplyHotkeyAndStartup(AppSettings settings, bool firstRun)
    {
        var general = settings.General;
        var hotkeyKey = general.HotkeyEnabled ? general.Hotkey : null;
        if (hotkeyKey != _appliedHotkey || firstRun)
        {
            _appliedHotkey = hotkeyKey;
            if (hotkeyKey is null)
            {
                _hotkeyWindow.Unregister();
                _host.Log.Info("全域快捷鍵已停用");
            }
            else if (HotkeyParser.TryParse(hotkeyKey, out var hotkey))
            {
                if (_hotkeyWindow.Register(hotkey, out var error))
                {
                    _host.Log.Info($"全域快捷鍵已註冊:{hotkey}");
                }
                else
                {
                    var message = $"全域快捷鍵 {hotkey} 註冊失敗(可能已被其他程式使用):{error}";
                    _host.Log.Warning(message);
                    _notifyIcon.ShowBalloonTip(5000, "快捷鍵註冊失敗", message, ToolTipIcon.Warning);
                }
            }
        }

        // Only touch the scheduled task when the setting actually changes (not on every checkbox save).
        if (_appliedStartup is null)
        {
            _appliedStartup = general.StartWithWindows;
            ReconcileStartupTaskInBackground(general.StartWithWindows);
            return;
        }

        if (general.StartWithWindows != _appliedStartup)
        {
            var (ok, message) = StartupTask.SetEnabled(general.StartWithWindows);
            if (ok)
            {
                _appliedStartup = general.StartWithWindows;
                _host.Log.Info(general.StartWithWindows ? "已建立開機啟動工作" : "已移除開機啟動工作");
            }
            else
            {
                _host.Log.Error($"開機啟動設定失敗:{message}");
                _notifyIcon.ShowBalloonTip(5000, "開機啟動設定失敗", message, ToolTipIcon.Error);
                // Keep the stored setting truthful: revert it.
                _host.Settings.Update(_host.Settings.Current with
                {
                    General = _host.Settings.Current.General with { StartWithWindows = _appliedStartup.Value },
                });
                _host.Settings.Save();
            }
        }
    }

    // Fixes a missing or stale logon task (e.g. the exe was moved) without blocking startup. OperationLog is thread-safe.
    private void ReconcileStartupTaskInBackground(bool wanted) => _ = Task.Run(() =>
    {
        var (ok, message) = StartupTask.Reconcile(wanted);
        if (message is null)
        {
            return;
        }

        if (ok)
        {
            _host.Log.Info(message);
        }
        else
        {
            _host.Log.Warning(message);
        }
    });

    // SystemEvents thread: only thread-safe calls here.
    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        switch (e.Mode)
        {
            case PowerModes.Suspend:
                _host.Log.Info("系統進入睡眠/休眠");
                break;
            case PowerModes.Resume:
                _host.Monitor.Reset();
                _host.Coordinator.Reset();
                _host.Log.Info("系統已喚醒:已重設監控與自動清理計時器");
                break;
        }
    }
}
