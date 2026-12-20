namespace WinMemCleaner.Core.Services;

public sealed class ProcessExclusionFilter
{
    public static readonly IReadOnlyList<string> DefaultExclusions =
        new[] { "System", "Registry", "dwm.exe", "explorer.exe" };

    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);

    public ProcessExclusionFilter(IEnumerable<string>? userExclusions = null)
    {
        foreach (var name in DefaultExclusions)
        {
            _names.Add(Normalize(name));
        }

        if (userExclusions is null)
        {
            return;
        }

        foreach (var name in userExclusions)
        {
            var normalized = Normalize(name);
            if (normalized.Length > 0)
            {
                _names.Add(normalized);
            }
        }
    }

    public static bool IsDefault(string? name) =>
        DefaultExclusions.Any(d => string.Equals(Normalize(d), Normalize(name), StringComparison.OrdinalIgnoreCase));

    public bool IsExcluded(string? processName) => _names.Contains(Normalize(processName));

    public static string Normalize(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^4]
            : trimmed;
    }
}
