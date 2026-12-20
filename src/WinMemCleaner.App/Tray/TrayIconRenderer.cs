using System.Drawing.Drawing2D;
using System.Drawing.Text;
using WinMemCleaner.App.Interop;
using WinMemCleaner.Core.Presentation;

namespace WinMemCleaner.App.Tray;

/// <summary>
/// Draws the usage percentage into a tray icon. Every replaced icon is disposed and its HICON destroyed
/// (Icon.FromHandle does not own the handle), so repeated redraws do not leak GDI objects.
/// </summary>
internal sealed class TrayIconRenderer : IDisposable
{
    private readonly NotifyIcon _target;
    private Icon? _icon;
    private IntPtr _handle;
    private string? _lastText;
    private UsageLevel _lastLevel;

    public TrayIconRenderer(NotifyIcon target)
    {
        _target = target;
    }

    public static Color BackgroundFor(UsageLevel level) => level switch
    {
        UsageLevel.High => Color.FromArgb(198, 40, 40),
        UsageLevel.Warning => Color.FromArgb(249, 168, 37),
        _ => Color.FromArgb(46, 125, 50),
    };

    public static Color ForegroundFor(UsageLevel level) => level == UsageLevel.Warning ? Color.Black : Color.White;

    /// <summary>Redraws only when the displayed text or level changed. Returns true if the icon was replaced.</summary>
    public bool Update(double usedPercent)
    {
        var text = TrayTextFormatter.IconText(usedPercent);
        var level = UsageLevelClassifier.Classify(usedPercent);
        if (_icon is not null && text == _lastText && level == _lastLevel)
        {
            return false;
        }

        var handle = Draw(text, level);
        var icon = Icon.FromHandle(handle);
        var oldIcon = _icon;
        var oldHandle = _handle;

        _target.Icon = icon;
        _icon = icon;
        _handle = handle;
        _lastText = text;
        _lastLevel = level;

        Release(oldIcon, oldHandle);
        return true;
    }

    public void Dispose()
    {
        _target.Visible = false;
        var icon = _icon;
        var handle = _handle;
        _icon = null;
        _handle = IntPtr.Zero;
        Release(icon, handle);
    }

    private static IntPtr Draw(string text, UsageLevel level)
    {
        var size = Math.Max(16, SystemInformation.SmallIconSize.Width);
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        using (var background = new SolidBrush(BackgroundFor(level)))
        using (var foreground = new SolidBrush(ForegroundFor(level)))
        using (var font = new Font("Segoe UI", size * (text.Length > 1 ? 0.56f : 0.75f), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.FillRectangle(background, 0, 0, size, size);
            g.DrawString(text, font, foreground, new RectangleF(-1, 0, size + 2, size + 1), format);
        }

        return bitmap.GetHicon();
    }

    private static void Release(Icon? icon, IntPtr handle)
    {
        icon?.Dispose();
        if (handle != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(handle);
        }
    }
}
