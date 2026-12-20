using System.Globalization;
using System.Text;
using WinMemCleaner.Core.Presentation;

namespace WinMemCleaner.App.Logging;

/// <summary>Append-only log file under %AppData%\WinMemCleaner\logs. Never throws.</summary>
internal sealed class AppLog
{
    private const long MaxBytes = 1_000_000;

    private readonly object _gate = new();
    private readonly string _path;
    private int _writesSinceCheck;

    public AppLog(string? path = null)
    {
        _path = path ?? DefaultPath;
    }

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "WinMemCleaner",
        "logs",
        "app.log");

    public string FilePath => _path;

    public void Write(LogEntry entry) =>
        Write($"{entry.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} [{entry.Level}] {entry.Message}");

    public void Write(string line)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                if (++_writesSinceCheck >= 50 || !File.Exists(_path))
                {
                    _writesSinceCheck = 0;
                    Rotate();
                }

                File.AppendAllText(_path, line + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception)
            {
                // Logging must never break the app.
            }
        }
    }

    private void Rotate()
    {
        var info = new FileInfo(_path);
        if (info.Exists && info.Length > MaxBytes)
        {
            File.Move(_path, _path + ".1", overwrite: true);
        }
    }
}
