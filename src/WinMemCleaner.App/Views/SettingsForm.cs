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
    private readonly ToggleBox _startWithWindows = new() { Text = "開機時自動啟動(以工作排程器最高權限執行)" };
    private readonly ToggleBox _hotkeyEnabled = new() { Text = "啟用全域快捷鍵(觸發立即清理)" };
    private readonly TextBox _hotkeyBox = new() { ReadOnly = true, Width = 200 };
    private readonly Label _hotkeyStatus = new() { AutoSize = true, ForeColor = Theme.Danger };
    private string _hotkeyText;

    // Auto clean
    private readonly ToggleBox _autoEnabled = new() { Text = "啟用自動清理(總開關)" };
    private readonly ToggleBox _thresholdEnabled = new() { Text = "使用率閾值觸發" };
    private readonly NumericUpDown _thresholdPercent = Number(50, 99);
    private readonly NumericUpDown _thresholdSeconds = Number(1, 3600);
    private readonly ToggleBox _scheduleEnabled = new() { Text = "定時觸發" };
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
        ClientSize = new Size(720, 480);
        Theme.StyleForm(this);

        var pages = new (string Nav, Panel Page)[]
        {
            ("一般/啟動", BuildGeneralTab()),
            ("自動清理", BuildAutoCleanTab()),
            ("排除清單", BuildExclusionsTab()),
        };
        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 12, 12, 8) };
        var sidebar = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            Width = 168,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(12, 12, 0, 0),
        };
        var navButtons = new List<Button>();
        void Select(int index)
        {
            for (var i = 0; i < pages.Length; i++)
            {
                var active = i == index;
                pages[i].Page.Visible = active;
                var nav = navButtons[i];
                nav.BackColor = active ? Theme.Zinc900 : Theme.Bg;
                nav.ForeColor = active ? Theme.Emerald400 : Theme.Zinc400;
                nav.FlatAppearance.BorderColor = active ? Theme.Zinc700 : Theme.Bg;
            }
        }

        for (var i = 0; i < pages.Length; i++)
        {
            var index = i;
            var nav = new Button
            {
                Text = pages[i].Nav,
                Width = 148,
                Height = 34,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(6, 0, 0, 0),
                Margin = new Padding(0, 0, 0, 4),
            };
            Theme.StyleButton(nav);
            nav.FlatAppearance.MouseOverBackColor = Theme.Zinc900;
            nav.Click += (_, _) => Select(index);
            navButtons.Add(nav);
            sidebar.Controls.Add(nav);
            pages[i].Page.Dock = DockStyle.Fill;
            content.Controls.Add(pages[i].Page);
        }

        Select(0);

        var ok = new Button { Text = "確定", DialogResult = DialogResult.OK, Width = 84, Height = 32 };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Width = 84, Height = 32 };
        Theme.StyleButton(ok, primary: true);
        Theme.StyleButton(cancel);
        ok.Click += (_, _) => Result = Collect();
        var buttons = new Panel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(8) };
        var primaryRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            WrapContents = false,
        };
        var manageRow = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false };
        var import = new Button { Text = "匯入", Width = 84, Height = 32 };
        var export = new Button { Text = "匯出", Width = 84, Height = 32 };
        Theme.StyleButton(import);
        Theme.StyleButton(export);
        import.Click += (_, _) => ImportSettings();
        export.Click += (_, _) => ExportSettings();
        primaryRow.Controls.Add(cancel);
        primaryRow.Controls.Add(ok);
        manageRow.Controls.Add(import);
        manageRow.Controls.Add(export);
        buttons.Controls.Add(primaryRow);
        buttons.Controls.Add(manageRow);
        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(content);
        Controls.Add(sidebar);
        Controls.Add(buttons);
        LoadValues(current);
        RefreshExclusions();
    }

    /// <summary>Valid after the dialog closed with OK.</summary>
    public AppSettings Result { get; private set; } = AppSettings.Default;

    private static NumericUpDown Number(int min, int max)
    {
        var n = new NumericUpDown { Minimum = min, Maximum = max, Width = 84 };
        Theme.StyleInput(n);
        return n;
    }

    private Panel BuildGeneralTab()
    {
        var page = new SectionPanel("一般/啟動");
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
        };
        Theme.StyleInput(_hotkeyBox);
        _hotkeyBox.KeyDown += OnHotkeyKeyDown;
        _hotkeyBox.Cursor = Cursors.Hand;
        _hotkeyStatus.Font = Theme.Ui(9f);
        var hotkeyRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
        hotkeyRow.Controls.Add(new Label { Text = "快捷鍵:", AutoSize = true, Margin = new Padding(0, 6, 3, 0) });
        hotkeyRow.Controls.Add(_hotkeyBox);
        flow.Controls.Add(_startWithWindows);
        flow.Controls.Add(_hotkeyEnabled);
        flow.Controls.Add(hotkeyRow);
        flow.Controls.Add(Theme.Muted("點選欄位後直接按下組合鍵(需含 Ctrl/Alt/Shift,按鍵限 A-Z、0-9、F1-F24)"));
        flow.Controls.Add(_hotkeyStatus);
        page.Controls.Add(flow);
        return page;
    }

    private Panel BuildAutoCleanTab()
    {
        var page = new SectionPanel("自動清理");
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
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
            else if (left is ToggleBox)
            {
                grid.SetColumnSpan(left, 3); // otherwise the toggle's label is clipped by the 190px first column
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

    private Panel BuildExclusionsTab()
    {
        var page = new SectionPanel("排除清單");
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36 };
        var add = new Button { Text = "新增", AutoSize = true };
        Theme.StyleButton(add);
        Theme.StyleInput(_exclusionInput);
        Theme.StyleButton(_removeButton);
        Theme.StyleInput(_exclusionList);
        top.Controls.Add(new Label { Text = "程序名稱:", AutoSize = true, Margin = new Padding(0, 6, 3, 0) });
        top.Controls.Add(_exclusionInput);
        top.Controls.Add(add);
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(0, 6, 0, 0) };
        bottom.Controls.Add(_removeButton);
        var hint = Theme.Muted("預設項目不可移除;名稱不分大小寫,.exe 可省略");
        hint.Margin = new Padding(12, 8, 3, 0);
        bottom.Controls.Add(hint);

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
            return;
        }

        MessageBox.Show(this, $"已匯出到:\n{dialog.FileName}", "匯出設定", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void LoadValues(AppSettings s)
    {
        _hotkeyText = s.General.Hotkey;
        _startWithWindows.Checked = s.General.StartWithWindows;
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
