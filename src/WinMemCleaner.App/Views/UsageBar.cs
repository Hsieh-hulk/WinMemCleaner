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
        e.Graphics.Clear(SystemColors.ControlLight);
        var level = UsageLevelClassifier.Classify(_percent);
        var fillWidth = (int)(rect.Width * _percent / 100.0);
        if (fillWidth > 0)
        {
            using var fill = new SolidBrush(TrayIconRenderer.BackgroundFor(level));
            e.Graphics.FillRectangle(fill, 0, 0, fillWidth, rect.Height);
        }

        var text = $"{_percent:F1}%";
        TextRenderer.DrawText(
            e.Graphics,
            text,
            Font,
            rect,
            SystemColors.ControlText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
