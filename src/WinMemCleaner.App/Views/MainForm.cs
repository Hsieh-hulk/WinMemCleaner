using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Presentation;

namespace WinMemCleaner.App.Views;

/// <summary>Main window. All public members must be called on the UI thread.</summary>
internal sealed class MainForm : Form
{
    private const int MaxLogLines = 200;

    private readonly AppHost _host;
    private readonly Label _banner = new();
    private readonly UsageBar _bar = new();
    private readonly Label _usageLabel = new();
    private readonly Dictionary<CleanActions, CheckBox> _checks = new();
    private readonly Label _modeLabel = new();
    private readonly Button _cleanButton = new();
    private readonly Label _resultLabel = new();
    private readonly ListBox _logList = new();
    private bool _updating;

    public MainForm(AppHost host)
    {
        _host = host;
        Text = "WinMemCleaner";
        Icon = AppIcon.Default;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(720, 620);
        MinimumSize = new Size(560, 540);

        BuildLayout();
        LoadFromSettings();
        RestoreSavedBounds(host.Settings.Current.Window);
        ResizeEnd += (_, _) => SaveBounds();
        foreach (var entry in host.Log.Snapshot())
        {
            AppendLog(entry);
        }
    }

    public event Action? SettingsRequested;

    public event Action? CleanRequested;

    public void UpdateSnapshot(MemorySnapshot s)
    {
        _bar.Percent = s.UsedPercent;
        _usageLabel.Text = $"已用 {ByteFormatter.Format(s.UsedPhysical)}  ·  可用 {ByteFormatter.Format(s.AvailablePhysical)}  ·  總共 {ByteFormatter.Format(s.TotalPhysical)}";
    }

    public void ShowCleanResult(CleanResult result) =>
        _resultLabel.Text = $"最近一次清理({DateTime.Now:HH:mm:ss}):{CleanResultFormatter.Summary(result)}";

    public void SetBusy(bool busy)
    {
        _cleanButton.Enabled = !busy && _host.IsElevated && CurrentActions() != CleanActions.None;
        _cleanButton.Text = busy ? "清理中…" : "立即清理";
    }

    public void AppendLog(LogEntry entry)
    {
        _logList.Items.Add($"{entry.Time:HH:mm:ss}  {(entry.Level == LogLevel.Info ? string.Empty : $"[{entry.Level}] ")}{entry.Message}");
        while (_logList.Items.Count > MaxLogLines)
        {
            _logList.Items.RemoveAt(0);
        }

        _logList.TopIndex = Math.Max(0, _logList.Items.Count - 1);
    }

    /// <summary>Remembers the current position and size (call before hiding or closing the window).</summary>
    public void SaveBounds()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        var normal = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        _host.SaveWindow(new WindowSettings
        {
            X = normal.X,
            Y = normal.Y,
            Width = normal.Width,
            Height = normal.Height,
            Maximized = WindowState == FormWindowState.Maximized,
        });
    }

    private void RestoreSavedBounds(WindowSettings? saved)
    {
        if (saved is null)
        {
            return;
        }

        var rect = new Rectangle(saved.X, saved.Y, saved.Width, saved.Height);
        var onScreen = Screen.AllScreens.Any(screen =>
        {
            var overlap = Rectangle.Intersect(screen.WorkingArea, rect);
            return overlap.Width >= 100 && overlap.Height >= 50;
        });
        if (!onScreen)
        {
            return;
        }

        StartPosition = FormStartPosition.Manual;
        Bounds = rect;
        if (saved.Maximized)
        {
            WindowState = FormWindowState.Maximized;
        }
    }

    /// <summary>Re-reads clean actions from settings (e.g. after the tray menu changed the mode).</summary>
    public void LoadFromSettings()
    {
        _updating = true;
        var actions = _host.Settings.Current.CleanActions;
        foreach (var (action, box) in _checks)
        {
            box.Checked = (actions & action) != 0;
        }

        _updating = false;
        UpdateModeLabel(actions);
        SetBusy(_host.IsBusy);
    }

    private CleanActions CurrentActions() =>
        _checks.Aggregate(CleanActions.None, (acc, kv) => kv.Value.Checked ? acc | kv.Key : acc);

    private void UpdateModeLabel(CleanActions actions) =>
        _modeLabel.Text = $"目前模式:{CleanPresets.MatchName(actions)}";

    private void OnCheckChanged()
    {
        if (_updating)
        {
            return;
        }

        var actions = CurrentActions();
        UpdateModeLabel(actions);
        _host.ApplySettings(_host.Settings.Current with { CleanActions = actions });
        SetBusy(_host.IsBusy);
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(12),
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // banner
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // usage
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // actions
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // result
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // log

        _banner.Dock = DockStyle.Fill;
        _banner.AutoSize = true;
        _banner.BackColor = Color.FromArgb(255, 235, 238);
        _banner.ForeColor = Color.FromArgb(183, 28, 28);
        _banner.Padding = new Padding(8);
        _banner.Margin = new Padding(0, 0, 0, 8);
        _banner.Visible = !_host.IsElevated || !_host.PrivilegesOk;
        _banner.Text = !_host.IsElevated
            ? "未以系統管理員權限執行,無法清理記憶體。請以系統管理員身分重新啟動。"
            : "部分權限啟用失敗,某些清理項目可能無法執行,詳見下方紀錄。";
        root.Controls.Add(_banner, 0, 0);

        var usage = new GroupBox { Text = "記憶體使用率", Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(10) };
        var usageLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, AutoSize = true };
        _bar.Dock = DockStyle.Fill;
        _bar.Height = 30;
        _usageLabel.AutoSize = true;
        _usageLabel.Text = "讀取中…";
        usageLayout.Controls.Add(_bar, 0, 0);
        usageLayout.Controls.Add(_usageLabel, 0, 1);
        usage.Controls.Add(usageLayout);
        root.Controls.Add(usage, 0, 1);

        var actions = new GroupBox { Text = "清理項目", Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(10) };
        var actionLayout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
        };
        foreach (var action in CleanPresets.SingleActions)
        {
            var box = new CheckBox { Text = CleanPresets.DisplayName(action), AutoSize = true };
            if (action == CleanActions.ProcessWorkingSets)
            {
                box.Text += "(程式再次使用時需重新載入,可能短暫變慢)";
            }

            box.CheckedChanged += (_, _) => OnCheckChanged();
            _checks[action] = box;
            actionLayout.Controls.Add(box);
        }

        _modeLabel.AutoSize = true;
        _modeLabel.Margin = new Padding(3, 8, 3, 4);
        actionLayout.Controls.Add(_modeLabel);

        _cleanButton.Text = "立即清理";
        _cleanButton.Size = new Size(200, 48);
        _cleanButton.Font = new Font(Font.FontFamily, 12f, FontStyle.Bold);
        _cleanButton.Click += (_, _) => CleanRequested?.Invoke();
        actionLayout.Controls.Add(_cleanButton);
        actions.Controls.Add(actionLayout);
        root.Controls.Add(actions, 0, 2);

        _resultLabel.AutoSize = true;
        _resultLabel.Text = "最近一次清理:尚未清理";
        _resultLabel.Margin = new Padding(3, 10, 3, 4);
        root.Controls.Add(_resultLabel, 0, 3);
        root.SizeChanged += (_, _) =>
            _resultLabel.MaximumSize = new Size(Math.Max(100, root.ClientSize.Width - root.Padding.Horizontal - 8), 0);

        var bottom = new Panel { Dock = DockStyle.Fill };
        _logList.Dock = DockStyle.Fill;
        _logList.HorizontalScrollbar = true;
        var settingsButton = new Button { Text = "設定…", Dock = DockStyle.Bottom, Height = 30 };
        settingsButton.Click += (_, _) => SettingsRequested?.Invoke();
        bottom.Controls.Add(_logList);
        bottom.Controls.Add(settingsButton);
        root.Controls.Add(bottom, 0, 4);

        Controls.Add(root);
    }
}
