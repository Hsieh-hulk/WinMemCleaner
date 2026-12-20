namespace WinMemCleaner.App;

/// <summary>
/// The executable's embedded icon (from <c>ApplicationIcon</c>), loaded once and shared by all windows so that
/// opening the settings dialog repeatedly does not create a new icon handle each time. Lives for the process lifetime.
/// </summary>
internal static class AppIcon
{
    private static readonly Lazy<Icon?> Shared = new(Load);

    public static Icon? Default => Shared.Value;

    private static Icon? Load()
    {
        try
        {
            return Environment.ProcessPath is { Length: > 0 } path ? Icon.ExtractAssociatedIcon(path) : null;
        }
        catch (Exception)
        {
            // A missing icon only affects cosmetics.
            return null;
        }
    }
}
