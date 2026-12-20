using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Presentation;
using WinMemCleaner.Core.Services;

namespace WinMemCleaner.App.Views;

/// <summary>Modal settings dialog with three tabs. <see cref="Result"/> holds the edited settings after OK.</summary>
internal sealed class SettingsForm : Form
{
    private sealed record ExclusionItem(string Name, bool IsDefault)
    {
        public override string ToString() => IsDefault ? $"{Name}(預設)" : Name;
    }

    private AppSettings _original;
    private AppSettings _working;

    // General
    private readonly CheckBox _startWithWindows = new() { Text = "開機時自動啟動(以工作排程器最高權限執行)", AutoSize = true };
    private readonly CheckBox _minimizeToTray = new() { Text = "最小化/關閉視窗時縮到系統匣", AutoSize = true };
    private readonly CheckBox _hotkeyEnabled = new() { Text = "啟用全域快捷鍵(觸發立即清理)", AutoSize = true };
    private readonly TextBox _hotkeyBox = new() { ReadOnly = true, Width = 200 };
    private readonly Label _hotkeyStatus = new() { AutoSize = true, ForeColor = Color.Firebrick };
    private string _hotkeyText;

    // Auto clean
    private readonly CheckBox _autoEnabled = new() { Text = "啟用自動清理(總開關)", AutoSize = true };
    private readonly CheckBox _thresholdEnabled = new() { Text = "使用率閾值觸發", AutoSize = true };
    private readonly NumericUpDown _thresholdPercent = Number(50, 99);
    private readonly NumericUpDown _thresholdSeconds = Number(1, 3600);
    private readonly CheckBox _scheduleEnabled = new() { Text = "定時觸發", AutoSize = true };
    private readonly NumericUpDown _scheduleMinutes = Number(1, 1440);
    private readonly NumericUpDown _cooldownSeconds = Number(0, 3600);

    // Exclusions
    private readonly ListBox _exclusionList = new() { Dock = DockStyle.Fill };
    private readonly TextBox _exclusionInput = new() { Width = 180 };
    private readonly Button _removeButton = new() { Text = "移除", Enabled = false, AutoSize = true };

    public SettingsForm(AppSettings current)
    {
        _original = current;
        _working = current;
        _hotkeyText = current.General.Hotkey;

        Text = "設定";
        Icon = AppIcon.Default;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(480, 400);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildGeneralTab());
        tabs.TabPages.Add(BuildAutoCleanTab());
        tabs.TabPages.Add(BuildExclusionsTab());

        var ok = new Button { Text = "確定", DialogResult = DialogResult.OK, Width = 80 };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Width = 80 };
        ok.Click += (_, _) => Result = Collect();
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 44,
            Padding = new Padding(8),
        };
        var import = new Button { Text = "匯入…", Width = 80 };
        var export = new Button { Text = "匯出…", Width = 80 };
        import.Click += (_, _) => ImportSettings();
        export.Click += (_, _) => ExportSettings();
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        buttons.Controls.Add(export);
        buttons.Controls.Add(import);
        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(tabs);
        Controls.Add(buttons);
        LoadValues(current);
        RefreshExclusions();
    }

    /// <summary>Valid after the dialog closed with OK.</summary>
    public AppSettings Result { get; private set; } = AppSettings.Default;

    private static NumericUpDown Number(int min, int max) => new() { Minimum = min, Maximum = max, Width = 80 };

    private TabPage BuildGeneralTab()
    {
        var page = new TabPage("一般/啟動");
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(12),
        };
        _hotkeyBox.KeyDown += OnHotkeyKeyDown;
        _hotkeyBox.Cursor = Cursors.Hand;
        var hotkeyRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
        hotkeyRow.Controls.Add(new Label { Text = "快捷鍵:", AutoSize = true, Margin = new Padding(3, 6, 3, 0) });
        hotkeyRow.Controls.Add(_hotkeyBox);
        flow.Controls.Add(_startWithWindows);
        flow.Controls.Add(_minimizeToTray);
        flow.Controls.Add(_hotkeyEnabled);
        flow.Controls.Add(hotkeyRow);
        flow.Controls.Add(new Label
        {
            Text = "點選欄位後直接按下組合鍵(需含 Ctrl/Alt/Shift,按鍵限 A-Z、0-9、F1-F24)",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
        });
        flow.Controls.Add(_hotkeyStatus);
        page.Controls.Add(flow);
        return page;
    }

    private TabPage BuildAutoCleanTab()
    {
        var page = new TabPage("自動清理");
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            Padding = new Padding(12),
            AutoScroll = true,
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        void Row(Control left, Control? value, string unit)
        {
            var row = grid.RowCount++;
            grid.Controls.Add(left, 0, row);
            if (value is not null)
            {
                grid.Controls.Add(value, 1, row);
            }

            grid.Controls.Add(new Label { Text = unit, AutoSize = true, Margin = new Padding(3, 6, 3, 0) }, 2, row);
        }

        Label L(string t) => new() { Text = t, AutoSize = true, Margin = new Padding(24, 6, 3, 0) };

        Row(_autoEnabled, null, string.Empty);
        Row(_thresholdEnabled, null, string.Empty);
        Row(L("使用率達到"), _thresholdPercent, "%(範圍 50–99)");
        Row(L("且持續"), _thresholdSeconds, "秒(範圍 1–3600)");
        Row(_scheduleEnabled, null, string.Empty);
        Row(L("每隔"), _scheduleMinutes, "分鐘(範圍 1–1440)");
        Row(new Label { Text = "兩次清理最短間隔(冷卻)", AutoSize = true, Margin = new Padding(3, 12, 3, 0) }, _cooldownSeconds, "秒(範圍 0–3600)");
        page.Controls.Add(grid);
        return page;
    }

    private TabPage BuildExclusionsTab()
    {
        var page = new TabPage("排除清單");
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 8, 8, 0) };
        var add = new Button { Text = "新增", AutoSize = true };
        top.Controls.Add(new Label { Text = "程序名稱:", AutoSize = true, Margin = new Padding(3, 6, 3, 0) });
        top.Controls.Add(_exclusionInput);
        top.Controls.Add(add);
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(8, 4, 8, 0) };
        bottom.Controls.Add(_removeButton);
        bottom.Controls.Add(new Label
        {
            Text = "預設項目不可移除;名稱不分大小寫,.exe 可省略",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(12, 8, 3, 0),
        });

        add.Click += (_, _) => AddExclusion();
        _exclusionInput.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                AddExclusion();
            }
        };
        _removeButton.Click += (_, _) => RemoveSelectedExclusion();
        _exclusionList.SelectedIndexChanged += (_, _) =>
            _removeButton.Enabled = _exclusionList.SelectedItem is ExclusionItem { IsDefault: false };

        page.Controls.Add(_exclusionList);
        page.Controls.Add(top);
        page.Controls.Add(bottom);
        return page;
    }

    private void ImportSettings()
    {
        using var dialog = new OpenFileDialog { Filter = "設定檔 (*.json)|*.json|所有檔案 (*.*)|*.*", Title = "匯入設定" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var reader = new SettingsService(dialog.FileName);
        var imported = reader.Load();
        if (reader.LastLoadError is { } error)
        {
            MessageBox.Show(this, $"無法匯入,目前設定未變更:\n{error}", "匯入設定", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // Loaded into the form only; nothing is applied until the user presses OK.
        _original = imported;
        _working = imported;
        LoadValues(imported);
        RefreshExclusions();
        MessageBox.Show(this, "已載入匯入的設定,按「確定」後才會套用。", "匯入設定", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ExportSettings()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "設定檔 (*.json)|*.json",
            Title = "匯出設定",
            FileName = "WinMemCleaner-settings.json",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var writer = new SettingsService(dialog.FileName);
        writer.Update(Collect());
        if (!writer.Save())
        {
            MessageBox.Show(this, $"匯出失敗:\n{writer.LastSaveError}", "匯出設定", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void LoadValues(AppSettings s)
    {
        _hotkeyText = s.General.Hotkey;
        _startWithWindows.Checked = s.General.StartWithWindows;
        _minimizeToTray.Checked = s.General.MinimizeToTray;
        _hotkeyEnabled.Checked = s.General.HotkeyEnabled;
        _hotkeyBox.Text = s.General.Hotkey;
        _autoEnabled.Checked = s.AutoClean.Enabled;
        _thresholdEnabled.Checked = s.AutoClean.ThresholdEnabled;
        _thresholdPercent.Value = Math.Clamp(s.AutoClean.ThresholdPercent, 50, 99);
        _thresholdSeconds.Value = Math.Clamp(s.AutoClean.ThresholdSeconds, 1, 3600);
        _scheduleEnabled.Checked = s.AutoClean.ScheduleEnabled;
        _scheduleMinutes.Value = Math.Clamp(s.AutoClean.ScheduleMinutes, 1, 1440);
        _cooldownSeconds.Value = Math.Clamp(s.AutoClean.CooldownSeconds, 0, 3600);
    }

    private AppSettings Collect() => (_original with
    {
        General = new GeneralSettings
        {
            StartWithWindows = _startWithWindows.Checked,
            MinimizeToTray = _minimizeToTray.Checked,
            HotkeyEnabled = _hotkeyEnabled.Checked,
            Hotkey = _hotkeyText,
        },
        AutoClean = new AutoCleanSettings
        {
            Enabled = _autoEnabled.Checked,
            ThresholdEnabled = _thresholdEnabled.Checked,
            ThresholdPercent = (int)_thresholdPercent.Value,
            ThresholdSeconds = (int)_thresholdSeconds.Value,
            ScheduleEnabled = _scheduleEnabled.Checked,
            ScheduleMinutes = (int)_scheduleMinutes.Value,
            CooldownSeconds = (int)_cooldownSeconds.Value,
        },
        UserExclusions = _working.UserExclusions,
    }).Sanitize();

    private void OnHotkeyKeyDown(object? sender, KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;
        if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin or Keys.None)
        {
            return;
        }

        var modifiers = HotkeyModifiers.None;
        if (e.Control)
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if (e.Alt)
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        if (e.Shift)
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        if (HotkeyParser.TryCreate(modifiers, (int)e.KeyCode, out var hotkey))
        {
            _hotkeyText = hotkey.ToString();
            _hotkeyBox.Text = _hotkeyText;
            _hotkeyStatus.Text = string.Empty;
        }
        else
        {
            _hotkeyStatus.Text = "不支援的組合:需含 Ctrl/Alt/Shift,按鍵限 A-Z、0-9、F1-F24";
        }
    }

    private void RefreshExclusions()
    {
        _exclusionList.Items.Clear();
        foreach (var name in ProcessExclusionFilter.DefaultExclusions)
        {
            _exclusionList.Items.Add(new ExclusionItem(name, true));
        }

        foreach (var name in _working.UserExclusions)
        {
            _exclusionList.Items.Add(new ExclusionItem(name, false));
        }

        _removeButton.Enabled = false;
    }

    private void AddExclusion()
    {
        var updated = _working.AddExclusion(_exclusionInput.Text);
        if (ReferenceEquals(updated, _working))
        {
            MessageBox.Show(this, "名稱為空、已存在或屬於預設項目,未新增。", "排除清單", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _working = updated;
        _exclusionInput.Clear();
        RefreshExclusions();
    }

    private void RemoveSelectedExclusion()
    {
        if (_exclusionList.SelectedItem is ExclusionItem { IsDefault: false } item
            && _working.TryRemoveExclusion(item.Name, out var updated))
        {
            _working = updated;
            RefreshExclusions();
        }
    }
}
