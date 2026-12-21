using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Presentation;

namespace WinMemCleaner.App.Views;

/// <summary>Main window. All public members must be called on the UI thread.</summary>
internal sealed class MainForm : Form
{
    private const int MaxLogLines = 200;

    private readonly AppHost _host;
    private readonly FlowLayoutPanel _kbdRow = new();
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
        ClientSize = new Size(720, 660);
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
        _resultLabel.Text = $"最近清理 {DateTime.Now:HH:mm:ss} · 淨釋放 {ByteFormatter.Format(result.FreedBytes)}(詳情見下方紀錄)";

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
        UpdateHotkeyBadges();
        UpdateModeLabel(actions);
        SetBusy(_host.IsBusy);
    }

    private void UpdateHotkeyBadges()
    {
        var general = _host.Settings.Current.General;
        _kbdRow.SuspendLayout();
        foreach (Control c in _kbdRow.Controls)
        {
            c.Dispose();
        }

        _kbdRow.Controls.Clear();
        if (general.HotkeyEnabled)
        {
            var label = Theme.Muted("快速清理:");
            label.Margin = new Padding(0, 1, 4, 0);
            _kbdRow.Controls.Add(label);
            foreach (var key in general.Hotkey.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                _kbdRow.Controls.Add(Theme.Kbd(key));
            }
        }

        _kbdRow.ResumeLayout();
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
        Theme.StyleForm(this);
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(16),
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // header
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // banner
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // usage
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // actions
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // result
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // log

        var header = new Panel { Dock = DockStyle.Fill, Height = 28, Margin = new Padding(0, 0, 0, 12) };
        var title = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false };
        title.Controls.Add(new Label
        {
            Text = "●",
            AutoSize = true,
            ForeColor = Theme.Emerald400,
            Margin = new Padding(0, 3, 6, 0),
        });
        title.Controls.Add(new Label
        {
            Text = "WINMEMCLEANER // MONITOR",
            AutoSize = true,
            ForeColor = Theme.Text,
            Font = Theme.Mono(12f, FontStyle.Bold),
        });
        _kbdRow.Dock = DockStyle.Right;
        _kbdRow.AutoSize = true;
        _kbdRow.WrapContents = false;
        _kbdRow.Padding = new Padding(0, 5, 0, 0);
        header.Controls.Add(_kbdRow);
        header.Controls.Add(title);
        root.Controls.Add(header, 0, 0);

        _banner.Dock = DockStyle.Fill;
        _banner.AutoSize = true;
        _banner.BackColor = Theme.DangerBg;
        _banner.ForeColor = Theme.Danger;
        _banner.Padding = new Padding(8);
        _banner.Margin = new Padding(0, 0, 0, 8);
        _banner.Visible = !_host.IsElevated || !_host.PrivilegesOk;
        _banner.Text = !_host.IsElevated
            ? "未以系統管理員權限執行,無法清理記憶體。請以系統管理員身分重新啟動。"
            : "部分權限啟用失敗,某些清理項目可能無法執行,詳見下方紀錄。";
        root.Controls.Add(_banner, 0, 1);

        var usage = new SectionPanel("記憶體使用率") { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 0, 0, 10) };
        var usageLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, AutoSize = true };
        _bar.Dock = DockStyle.Fill;
        _bar.Height = 30;
        _usageLabel.AutoSize = true;
        _usageLabel.Text = "讀取中…";
        _usageLabel.Font = Theme.Ui(10f);
        _usageLabel.ForeColor = Theme.Zinc400;
        _usageLabel.Margin = new Padding(0, 8, 0, 0);
        usageLayout.Controls.Add(_bar, 0, 0);
        usageLayout.Controls.Add(_usageLabel, 0, 1);
        usage.Controls.Add(usageLayout);
        root.Controls.Add(usage, 0, 2);

        var actions = new SectionPanel("清理項目") { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 0, 0, 0) };
        var actionLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            AutoSize = true,
        };
        actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var action in CleanPresets.SingleActions)
        {
            var box = new ToggleBox { Text = CleanPresets.DisplayName(action), Margin = new Padding(0, 3, 0, 3), Anchor = AnchorStyles.Left };
            if (action == CleanActions.ProcessWorkingSets)
            {
                box.Text += "(程式再次使用時需重新載入,可能短暫變慢)";
            }

            box.CheckedChanged += (_, _) => OnCheckChanged();
            _checks[action] = box;
            actionLayout.Controls.Add(box);
        }

        _modeLabel.AutoSize = true;
        _modeLabel.Anchor = AnchorStyles.Left;
        _modeLabel.Margin = new Padding(0, 10, 3, 8);
        _modeLabel.Font = Theme.Ui(10f);
        _modeLabel.ForeColor = Theme.Emerald400;
        actionLayout.Controls.Add(_modeLabel);

        _cleanButton.Text = "立即清理";
        _cleanButton.Size = new Size(200, 44);
        _cleanButton.Margin = new Padding(0);
        Theme.StyleButton(_cleanButton, primary: true);
        _cleanButton.Font = Theme.Ui(12f, FontStyle.Bold);
        _cleanButton.Click += (_, _) => CleanRequested?.Invoke();

        var infoButton = new Button { Text = "ⓘ 項目說明", Size = new Size(140, 44), Margin = new Padding(0), Anchor = AnchorStyles.Right };
        Theme.StyleButton(infoButton);
        infoButton.Click += (_, _) =>
        {
            using var dialog = new CleanInfoForm();
            dialog.ShowDialog(this);
        };

        var buttonRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true, Margin = new Padding(0) };
        buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttonRow.Controls.Add(_cleanButton, 0, 0);
        buttonRow.Controls.Add(infoButton, 1, 0);
        actionLayout.Controls.Add(buttonRow);
        actions.Controls.Add(actionLayout);
        root.Controls.Add(actions, 0, 3);

        _resultLabel.AutoSize = true;
        _resultLabel.Text = "最近清理:尚未清理";
        _resultLabel.Font = Theme.Ui(10f);
        _resultLabel.ForeColor = Theme.Zinc400;
        _resultLabel.Margin = new Padding(0, 12, 3, 6);
        root.Controls.Add(_resultLabel, 0, 4);
        root.SizeChanged += (_, _) =>
            _resultLabel.MaximumSize = new Size(Math.Max(100, root.ClientSize.Width - root.Padding.Horizontal - 8), 0);

        var bottom = new Panel { Dock = DockStyle.Fill };
        _logList.Dock = DockStyle.Fill;
        _logList.HorizontalScrollbar = true;
        Theme.StyleInput(_logList);
        _logList.ForeColor = Theme.Zinc400;
        var settingsButton = new Button { Text = "設定", Dock = DockStyle.Bottom, Height = 32 };
        Theme.StyleButton(settingsButton);
        settingsButton.Click += (_, _) => SettingsRequested?.Invoke();
        bottom.Controls.Add(_logList);
        bottom.Controls.Add(settingsButton);
        root.Controls.Add(bottom, 0, 5);

        Controls.Add(root);
    }
}
