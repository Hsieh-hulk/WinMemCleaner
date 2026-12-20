using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinMemCleaner.Core.Models;

namespace WinMemCleaner.Core.Services;

/// <summary>Loads and saves <see cref="AppSettings"/>. Never throws: failures fall back to defaults and are reported via properties.</summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly HashSet<string> KnownKeys = typeof(AppSettings)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.GetCustomAttribute<JsonIgnoreAttribute>() is null)
        .Select(p => p.Name)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private readonly string _path;

    public SettingsService(string? path = null)
    {
        _path = path ?? DefaultPath;
        Current = AppSettings.Default;
    }

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "WinMemCleaner",
        "settings.json");

    public string FilePath => _path;

    public AppSettings Current { get; private set; }

    public string? LastLoadError { get; private set; }

    public string? LastSaveError { get; private set; }

    /// <summary>Replaces the in-memory settings (sanitized). Call <see cref="Save"/> to persist.</summary>
    public void Update(AppSettings settings) => Current = settings.Sanitize();

    public AppSettings Load()
    {
        LastLoadError = null;
        if (!File.Exists(_path))
        {
            LastLoadError = "Settings file not found; using defaults.";
            return Current = AppSettings.Default;
        }

        if (TryRead(_path, out var settings, out var error))
        {
            return Current = settings;
        }

        LastLoadError = error;
        return Current = AppSettings.Default;
    }

    public bool Save() => Write(_path);

    public bool Export(string path) => Write(path);

    /// <summary>Validates the whole file first; on any failure the current settings stay untouched.</summary>
    public bool Import(string path)
    {
        if (!TryRead(path, out var settings, out var error))
        {
            LastLoadError = error;
            return false;
        }

        LastLoadError = null;
        Current = settings;
        return true;
    }

    private bool Write(string path)
    {
        LastSaveError = null;
        string? temp = null;
        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Current, JsonOptions));
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            LastSaveError = ex.Message;
            TryDelete(temp);
            return false;
        }
    }

    private static bool TryRead(string path, out AppSettings settings, out string? error)
    {
        settings = AppSettings.Default;
        error = null;
        try
        {
            var text = File.ReadAllText(path);
            var parsed = JsonSerializer.Deserialize<AppSettings>(text, JsonOptions);
            if (parsed is null)
            {
                error = "Settings file is empty or null.";
                return false;
            }

            if (!HasKnownKey(text))
            {
                error = "不是 WinMemCleaner 的設定檔(找不到任何已知的設定欄位)。";
                return false;
            }

            settings = parsed.Sanitize();
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool HasKnownKey(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.EnumerateObject().Any(property => KnownKeys.Contains(property.Name));
    }

    private static void TryDelete(string? path)
    {
        try
        {
            if (path is not null && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Best effort: a leftover temp file is harmless.
        }
    }
}
