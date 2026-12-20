using System.Text.Json.Serialization;
using WinMemCleaner.Core.Presentation;
using WinMemCleaner.Core.Services;

namespace WinMemCleaner.Core.Models;

public sealed record AutoCleanSettings
{
    /// <summary>Master switch (tray menu). When false, neither threshold nor schedule triggers fire.</summary>
    public bool Enabled { get; init; } = true;

    public bool ThresholdEnabled { get; init; }

    public int ThresholdPercent { get; init; } = 80;

    public int ThresholdSeconds { get; init; } = 5;

    public bool ScheduleEnabled { get; init; }

    public int ScheduleMinutes { get; init; } = 30;

    public int CooldownSeconds { get; init; } = 60;

    public AutoCleanSettings Sanitize() => this with
    {
        ThresholdPercent = Math.Clamp(ThresholdPercent, 50, 99),
        ThresholdSeconds = Math.Max(1, ThresholdSeconds),
        ScheduleMinutes = Math.Max(1, ScheduleMinutes),
        CooldownSeconds = Math.Max(0, CooldownSeconds),
    };
}

public sealed record GeneralSettings
{
    public bool StartWithWindows { get; init; }

    public bool HotkeyEnabled { get; init; } = true;

    public string Hotkey { get; init; } = Presentation.Hotkey.Default.ToString();

    public GeneralSettings Sanitize() => HotkeyParser.TryParse(Hotkey, out var parsed)
        ? this with { Hotkey = parsed.ToString() }
        : this with { Hotkey = Presentation.Hotkey.Default.ToString() };
}

/// <summary>Last position and size of the main window (outer bounds in pixels, restore bounds when maximized).</summary>
public sealed record WindowSettings
{
    public const int MinSize = 300;
    public const int MaxSize = 20000;
    public const int MaxCoordinate = 100000;

    public int X { get; init; }

    public int Y { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }

    public bool Maximized { get; init; }

    /// <summary>Returns null when the stored geometry is not plausible, so the default placement is used instead.</summary>
    public WindowSettings? Sanitize() =>
        Width is < MinSize or > MaxSize
        || Height is < MinSize or > MaxSize
        || Math.Abs(X) > MaxCoordinate
        || Math.Abs(Y) > MaxCoordinate
            ? null
            : this;
}

public sealed record AppSettings
{
    public const int MinPollIntervalMs = 1000;
    public const int MaxPollIntervalMs = 2000;

    public int Version { get; init; } = 1;

    public int PollIntervalMs { get; init; } = 1500;

    public CleanActions CleanActions { get; init; } =
        CleanActions.LowPriorityStandby | CleanActions.ModifiedPage | CleanActions.SystemFileCache;

    public AutoCleanSettings AutoClean { get; init; } = new();

    public GeneralSettings General { get; init; } = new();

    /// <summary>Null until the user has moved or resized the main window.</summary>
    public WindowSettings? Window { get; init; }

    /// <summary>User-added exclusions only; built-in defaults are never persisted.</summary>
    public IReadOnlyList<string> UserExclusions { get; init; } = Array.Empty<string>();

    public static AppSettings Default => new();

    /// <summary>Built-in defaults plus user exclusions. Computed, never serialized.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> EffectiveExclusions =>
        ProcessExclusionFilter.DefaultExclusions.Concat(UserExclusions).ToList();

    public AppSettings Sanitize()
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in UserExclusions ?? Array.Empty<string>())
        {
            var normalized = ProcessExclusionFilter.Normalize(raw);
            if (normalized.Length > 0
                && !ProcessExclusionFilter.IsDefault(normalized)
                && seen.Add(normalized))
            {
                names.Add(normalized);
            }
        }

        return this with
        {
            PollIntervalMs = Math.Clamp(PollIntervalMs, MinPollIntervalMs, MaxPollIntervalMs),
            AutoClean = (AutoClean ?? new AutoCleanSettings()).Sanitize(),
            General = (General ?? new GeneralSettings()).Sanitize(),
            Window = Window?.Sanitize(),
            UserExclusions = names,
        };
    }

    public AppSettings AddExclusion(string name)
    {
        var normalized = ProcessExclusionFilter.Normalize(name);
        if (normalized.Length == 0 || ProcessExclusionFilter.IsDefault(normalized)
            || UserExclusions.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            return this;
        }

        return this with { UserExclusions = UserExclusions.Append(normalized).ToList() };
    }

    /// <summary>Default entries cannot be removed; returns false for them and for unknown names.</summary>
    public bool TryRemoveExclusion(string name, out AppSettings result)
    {
        var normalized = ProcessExclusionFilter.Normalize(name);
        var remaining = UserExclusions
            .Where(n => !string.Equals(n, normalized, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var removed = remaining.Count != UserExclusions.Count;
        result = removed ? this with { UserExclusions = remaining } : this;
        return removed;
    }
}
