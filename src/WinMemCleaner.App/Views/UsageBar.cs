using WinMemCleaner.App.Tray;
using WinMemCleaner.Core.Presentation;

namespace WinMemCleaner.App.Views;

/// <summary>Owner-drawn progress bar whose color follows the usage level (the stock ProgressBar cannot be recolored).</summary>
internal sealed class UsageBar : Control
{
    private double _percent;

    public UsageBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw, true);
        Height = 28;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public double Percent
    {
        get => _percent;
        set
        {
            var clamped = double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 100);
            if (Math.Abs(clamped - _percent) < 0.05)
            {
                return;
            }

            _percent = clamped;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var rect = ClientRectangle;
        e.Graphics.Clear(Theme.Bg);
        var level = UsageLevelClassifier.Classify(_percent);
        var inner = Rectangle.Inflate(rect, -1, -1);
        var fillWidth = (int)(inner.Width * _percent / 100.0);
        if (fillWidth > 0)
        {
            using var fill = new SolidBrush(TrayIconRenderer.BackgroundFor(level));
            e.Graphics.FillRectangle(fill, inner.X, inner.Y, fillWidth, inner.Height);
        }

        using (var border = new Pen(Theme.Zinc800))
        {
            e.Graphics.DrawRectangle(border, 0, 0, rect.Width - 1, rect.Height - 1);
        }

        var text = $"{_percent:F1}%";
        using var mono = Theme.Mono(11f, FontStyle.Bold);
        TextRenderer.DrawText(
            e.Graphics,
            text,
            mono,
            rect,
            Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
