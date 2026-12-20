using System.Runtime.InteropServices;

namespace WinMemCleaner.App.Views;

/// <summary>Developer Cyber palette (near-black surfaces, zinc borders, emerald accent, monospace values).</summary>
internal static class Theme
{
    public static readonly Color Bg = Color.FromArgb(0x09, 0x09, 0x0B);
    public static readonly Color Surface = Color.FromArgb(0x11, 0x11, 0x13);
    public static readonly Color SurfaceHeader = Color.FromArgb(0x16, 0x16, 0x19);
    public static readonly Color Zinc900 = Color.FromArgb(0x18, 0x18, 0x1B);
    public static readonly Color Zinc800 = Color.FromArgb(0x27, 0x27, 0x2A);
    public static readonly Color Zinc700 = Color.FromArgb(0x3F, 0x3F, 0x46);
    public static readonly Color Zinc500 = Color.FromArgb(0x71, 0x71, 0x7A);
    public static readonly Color Zinc400 = Color.FromArgb(0xA1, 0xA1, 0xAA);
    public static readonly Color Zinc300 = Color.FromArgb(0xD4, 0xD4, 0xD8);
    public static readonly Color Text = Color.FromArgb(0xE4, 0xE4, 0xE7);
    public static readonly Color Emerald400 = Color.FromArgb(0x34, 0xD3, 0x99);
    public static readonly Color Emerald300 = Color.FromArgb(0x6E, 0xE7, 0xB7);
    public static readonly Color EmeraldDim = Color.FromArgb(0x10, 0x3A, 0x2C);
    public static readonly Color EmeraldBorder = Color.FromArgb(0x1D, 0x7A, 0x5A);
    public static readonly Color Danger = Color.FromArgb(0xF8, 0x71, 0x71);
    public static readonly Color DangerBg = Color.FromArgb(0x2A, 0x12, 0x15);

    public static Font Mono(float size = 10f, FontStyle style = FontStyle.Regular) => new("Consolas", size, style);

    /// <summary>CJK-capable sans font for all text with Chinese; Consolas is kept only for Latin/number elements.</summary>
    public static Font Ui(float size = 10f, FontStyle style = FontStyle.Regular) => new("Microsoft JhengHei UI", size, style);

    private static void DarkScrollbars(Control c)
    {
        void Apply() => _ = SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
        if (c.IsHandleCreated)
        {
            Apply();
        }
        else
        {
            c.HandleCreated += (_, _) => Apply();
        }
    }

    /// <summary>Dark title bar on Windows 10 1809+/11; silently ignored elsewhere.</summary>
    public static void DarkTitleBar(Form form)
    {
        void Apply()
        {
            var on = 1;
            _ = DwmSetWindowAttribute(form.Handle, 20, ref on, sizeof(int));
        }

        if (form.IsHandleCreated)
        {
            Apply();
        }
        else
        {
            form.HandleCreated += (_, _) => Apply();
        }
    }

    public static void StyleForm(Form form)
    {
        form.BackColor = Bg;
        form.ForeColor = Text;
        DarkTitleBar(form);
    }

    public static void StyleButton(Button b, bool primary = false)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.UseVisualStyleBackColor = false;
        b.Font = Ui(10f, primary ? FontStyle.Bold : FontStyle.Regular);
        b.Cursor = Cursors.Hand;
        b.FlatAppearance.BorderSize = 1;
        void Refresh()
        {
            if (primary && b.Enabled)
            {
                b.BackColor = Emerald400;
                b.ForeColor = Color.FromArgb(0x09, 0x09, 0x0B);
                b.FlatAppearance.BorderColor = Emerald400;
                b.FlatAppearance.MouseOverBackColor = Emerald300;
                b.FlatAppearance.MouseDownBackColor = Emerald400;
            }
            else
            {
                b.BackColor = Zinc900;
                b.ForeColor = b.Enabled ? Text : Zinc500;
                b.FlatAppearance.BorderColor = Zinc700;
                b.FlatAppearance.MouseOverBackColor = Zinc800;
                b.FlatAppearance.MouseDownBackColor = Zinc700;
            }
        }

        b.EnabledChanged += (_, _) => Refresh();
        // The system draws disabled flat-button text in a color we cannot set, so repaint it in a readable dim tone.
        b.Paint += (_, e) =>
        {
            if (b.Enabled)
            {
                return;
            }

            e.Graphics.Clear(Bg);
            using var pen = new Pen(Zinc800);
            e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
            TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, Zinc500,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        };
        Refresh();
    }

    public static void StyleInput(Control c)
    {
        c.BackColor = Bg;
        c.ForeColor = Emerald300;
        c.Font = c is ListBox ? Ui(10f) : Mono(10f);
        switch (c)
        {
            case TextBox t:
                t.BorderStyle = BorderStyle.FixedSingle;
                break;
            case ListBox l:
                l.BorderStyle = BorderStyle.FixedSingle;
                l.IntegralHeight = false;
                DarkScrollbars(l);
                break;
            case NumericUpDown n:
                n.BorderStyle = BorderStyle.FixedSingle;
                break;
        }
    }

    public static Label Muted(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Zinc500,
        Font = Ui(9f),
    };

    /// <summary>Monospace shortcut badge, like the design's &lt;kbd&gt;.</summary>
    public static Label Kbd(string text) => new()
    {
        Text = text,
        AutoSize = true,
        BackColor = Zinc900,
        ForeColor = Zinc300,
        Font = Mono(9f),
        BorderStyle = BorderStyle.FixedSingle,
        Padding = new Padding(3, 0, 3, 0),
        Margin = new Padding(3, 0, 0, 0),
    };

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? subAppName, string? subIdList);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}

/// <summary>Switch-style CheckBox (square track and knob). Keeps CheckBox behavior; only painting differs.</summary>
internal sealed class ToggleBox : CheckBox
{
    private const int TrackW = 36;
    private const int TrackH = 18;
    private const int Gap = 10;

    public ToggleBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        AutoSize = true;
        Cursor = Cursors.Hand;
        Padding = new Padding(0, 2, 0, 2);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
        return new Size(TrackW + Gap + text.Width + 2, Math.Max(TrackH, text.Height) + Padding.Vertical);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var y = (Height - TrackH) / 2;
        var track = new Rectangle(0, y, TrackW - 1, TrackH - 1);
        var on = Checked;
        var fill = on ? Theme.EmeraldDim : Theme.Zinc900;
        var border = Focused ? Theme.Emerald400 : on ? Theme.EmeraldBorder : Theme.Zinc700;
        using (var b = new SolidBrush(fill))
        {
            g.FillRectangle(b, track);
        }

        using (var p = new Pen(border))
        {
            g.DrawRectangle(p, track);
        }

        var knob = new Rectangle(on ? TrackW - 4 - 12 : 3, y + 3, 12, 12);
        using (var b = new SolidBrush(on ? Theme.Emerald400 : Theme.Zinc500))
        {
            g.FillRectangle(b, knob);
        }

        var textRect = new Rectangle(TrackW + Gap, 0, Width - TrackW - Gap, Height);
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            textRect,
            Enabled ? Theme.Text : Theme.Zinc500,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }
}

/// <summary>Bordered panel with a mono uppercase header strip; children go below the header via Padding.</summary>
internal sealed class SectionPanel : Panel
{
    private const int HeaderH = 30;

    public SectionPanel(string title)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        Title = title;
        Font = Theme.Ui(10f);
        Padding = new Padding(16, HeaderH + 12, 16, 12);
    }

    public string Title { get; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Surface);
        using (var b = new SolidBrush(Theme.SurfaceHeader))
        {
            g.FillRectangle(b, 1, 1, Width - 2, HeaderH);
        }

        using (var p = new Pen(Theme.Zinc800))
        {
            g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            g.DrawLine(p, 1, HeaderH, Width - 2, HeaderH);
        }

        TextRenderer.DrawText(
            g,
            Title.ToUpperInvariant(),
            Theme.Ui(9f),
            new Rectangle(16, 1, Width - 32, HeaderH),
            Theme.Zinc400,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}
