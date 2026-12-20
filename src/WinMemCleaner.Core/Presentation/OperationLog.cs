namespace WinMemCleaner.Core.Presentation;

public enum LogLevel
{
    Info,
    Warning,
    Error,
}

public sealed record LogEntry(DateTimeOffset Time, LogLevel Level, string Message);

/// <summary>Bounded, thread-safe in-memory operation log. <see cref="Added"/> is raised on the writer's thread.</summary>
public sealed class OperationLog
{
    private readonly object _gate = new();
    private readonly Queue<LogEntry> _entries = new();
    private readonly int _capacity;
    private readonly TimeProvider _time;

    public OperationLog(int capacity = 200, TimeProvider? time = null)
    {
        _capacity = Math.Max(1, capacity);
        _time = time ?? TimeProvider.System;
    }

    public event Action<LogEntry>? Added;

    public void Info(string message) => Add(LogLevel.Info, message);

    public void Warning(string message) => Add(LogLevel.Warning, message);

    public void Error(string message) => Add(LogLevel.Error, message);

    public void Add(LogLevel level, string message)
    {
        var entry = new LogEntry(_time.GetLocalNow(), level, message);
        lock (_gate)
        {
            _entries.Enqueue(entry);
            while (_entries.Count > _capacity)
            {
                _entries.Dequeue();
            }
        }

        try
        {
            Added?.Invoke(entry);
        }
        catch (Exception)
        {
            // A faulty subscriber must not break the writer.
        }
    }

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<LogEntry> Snapshot()
    {
        lock (_gate)
        {
            return _entries.ToArray();
        }
    }
}
