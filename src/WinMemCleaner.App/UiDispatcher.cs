namespace WinMemCleaner.App;

/// <summary>Posts work to the UI thread through a hidden control's handle. Safe to call from any thread.</summary>
internal sealed class UiDispatcher : IDisposable
{
    private readonly Control _anchor = new();
    private volatile bool _disposed;

    public UiDispatcher()
    {
        _ = _anchor.Handle; // force handle creation on the UI thread
    }

    public bool IsUiThread => !_anchor.InvokeRequired;

    public void Post(Action action)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            _anchor.BeginInvoke(action);
        }
        catch (InvalidOperationException)
        {
            // Handle already gone during shutdown (ObjectDisposedException derives from this).
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _anchor.Dispose();
    }
}

/// <summary>Keeps only the newest value and queues at most one UI callback, so a fast producer cannot flood the message queue.</summary>
internal sealed class LatestValuePoster<T> where T : struct
{
    private readonly UiDispatcher _dispatcher;
    private readonly Action<T> _handler;
    private readonly object _gate = new();
    private T _latest;
    private bool _pending;

    public LatestValuePoster(UiDispatcher dispatcher, Action<T> handler)
    {
        _dispatcher = dispatcher;
        _handler = handler;
    }

    public void Post(T value)
    {
        lock (_gate)
        {
            _latest = value;
            if (_pending)
            {
                return;
            }

            _pending = true;
        }

        _dispatcher.Post(Deliver);
    }

    private void Deliver()
    {
        T value;
        lock (_gate)
        {
            value = _latest;
            _pending = false;
        }

        _handler(value);
    }
}
