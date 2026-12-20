using System.Globalization;

namespace WinMemCleaner.Core.Presentation;

public static class ByteFormatter
{
    private static readonly string[] Units = { "B", "KB", "MB", "GB", "TB" };

    /// <summary>Binary units (1 KB = 1024 B), one decimal place; negative values keep their sign.</summary>
    public static string Format(long bytes)
    {
        var negative = bytes < 0;
        var value = Math.Abs((double)bytes);
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        var text = unit == 0
            ? ((long)value).ToString(CultureInfo.InvariantCulture)
            : value.ToString("F1", CultureInfo.InvariantCulture);
        return $"{(negative ? "-" : string.Empty)}{text} {Units[unit]}";
    }
}
