namespace WinMemCleaner.Core.Presentation;

public enum UsageLevel
{
    Normal,
    Warning,
    High,
}

/// <summary>Maps memory usage to the three display levels used by the tray icon and the usage bar.</summary>
public static class UsageLevelClassifier
{
    public const double WarningPercent = 70;
    public const double HighPercent = 85;

    public static UsageLevel Classify(double usedPercent)
    {
        if (double.IsNaN(usedPercent))
        {
            return UsageLevel.Normal;
        }

        if (usedPercent >= HighPercent)
        {
            return UsageLevel.High;
        }

        return usedPercent >= WarningPercent ? UsageLevel.Warning : UsageLevel.Normal;
    }
}
