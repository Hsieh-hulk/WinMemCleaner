using WinMemCleaner.Core.Presentation;

namespace WinMemCleaner.App.Views;

/// <summary>Read-only dialog explaining what each clean item touches and what it costs.</summary>
internal sealed class CleanInfoForm : Form
{
    private const int NameWidth = 210;
    private const int ScopeWidth = 330;
    private const int ImpactWidth = 330;
    private const int CellPad = 10;

    public CleanInfoForm()
    {
        Text = "清理項目說明";
        Icon = AppIcon.Default;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        var tableWidth = NameWidth + ScopeWidth + ImpactWidth;
        ClientSize = new Size(tableWidth + 32 + SystemInformation.VerticalScrollBarWidth, 640);
        MinimumSize = new Size(Width, 360);
        Theme.StyleForm(this);

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 3,
            Padding = new Padding(0, 0, 0, 16),
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, NameWidth));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ScopeWidth));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ImpactWidth));

        AddRow(table, Cell("項目", NameWidth, Theme.Zinc400, bold: true), Cell("清理範圍", ScopeWidth, Theme.Zinc400, bold: true), Cell("影響", ImpactWidth, Theme.Zinc400, bold: true));

        var index = 1;
        foreach (var action in CleanPresets.SingleActions)
        {
            var info = CleanPresets.Describe(action);
            AddRow(
                table,
                Cell($"{Circled(index++)} {CleanPresets.DisplayName(action)}", NameWidth, Theme.Emerald400, bold: true),
                Cell(info.Scope, ScopeWidth, Theme.Text),
                Cell(info.Impact, ImpactWidth, Theme.Zinc300));
        }

        AddRow(table, Cell("預設模式", NameWidth, Theme.Zinc400, bold: true), Cell("內容", ScopeWidth + ImpactWidth, Theme.Zinc400, bold: true), null);
        foreach (var preset in CleanPresets.All)
        {
            var names = string.Join(" + ", CleanPresets.SingleActions.Where(a => (preset.Actions & a) != 0).Select(CleanPresets.DisplayName));
            AddRow(table, Cell(preset.Name, NameWidth, Theme.Emerald400, bold: true), Cell(names, ScopeWidth + ImpactWidth, Theme.Text), null);
        }

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16, 8, 16, 8) };
        scroll.Controls.Add(table);

        var close = new Button { Text = "關閉", Dock = DockStyle.Bottom, Height = 36, DialogResult = DialogResult.Cancel };
        Theme.StyleButton(close);
        CancelButton = close;

        Controls.Add(scroll);
        Controls.Add(close);
    }

    private static string Circled(int n) => ((char)('①' + n - 1)).ToString();

    /// <summary>Adds one table row with a thin divider above it. A null last cell means the middle cell spans both columns.</summary>
    private static void AddRow(TableLayoutPanel table, Label first, Label second, Label? third)
    {
        var divider = new Panel { Height = 1, Dock = DockStyle.Fill, BackColor = Theme.Zinc800, Margin = new Padding(0) };
        var dividerRow = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(divider, 0, dividerRow);
        table.SetColumnSpan(divider, 3);

        var row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(first, 0, row);
        table.Controls.Add(second, 1, row);
        if (third is null)
        {
            table.SetColumnSpan(second, 2);
        }
        else
        {
            table.Controls.Add(third, 2, row);
        }
    }

    private static Label Cell(string text, int width, Color color, bool bold = false) => new()
    {
        Text = text,
        Font = bold ? Theme.Ui(10f, FontStyle.Bold) : Theme.Ui(10f),
        ForeColor = color,
        AutoSize = true,
        MaximumSize = new Size(width - CellPad * 2, 0),
        Margin = new Padding(CellPad, 10, CellPad, 10),
    };
}
