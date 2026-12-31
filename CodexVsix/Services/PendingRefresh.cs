namespace CodexVsix.Services;

// Combines frequent change notifications into one refresh at a time without losing the last change.
internal sealed class PendingRefresh
{
    private readonly object _sync = new();
    private bool _running;
    private bool _pending;

    // Returns true if the caller has to start the refresh loop.
    internal bool Add()
    {
        lock (_sync)
        {
            _pending = true;
            if (_running) return false;
            return _running = true;
        }
    }

    // Changes from here on need another refresh.
    internal void Begin()
    {
        lock (_sync) _pending = false;
    }

    // Ends the loop unless something changed since Begin.
    internal bool Continue()
    {
        lock (_sync) return _running = _pending;
    }
}
