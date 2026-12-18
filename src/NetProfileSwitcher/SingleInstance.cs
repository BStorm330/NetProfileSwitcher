namespace NetProfileSwitcher;

/// <summary>Keeps one window open. A second launch tells the first one to come to the front.</summary>
public sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\NetProfileSwitcher-7d3f2a91-instance";
    private const string EventName = @"Local\NetProfileSwitcher-7d3f2a91-show";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _showEvent;
    private RegisteredWaitHandle? _wait;

    private SingleInstance(Mutex mutex)
    {
        _mutex = mutex;
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
    }

    public static SingleInstance? TryAcquire(TimeSpan wait)
    {
        var m = new Mutex(false, MutexName);
        try
        {
            if (m.WaitOne(wait)) return new SingleInstance(m);
        }
        catch (AbandonedMutexException) { return new SingleInstance(m); }
        m.Dispose();
        return null;
    }

    public static void SignalExisting()
    {
        try
        {
            using var e = EventWaitHandle.OpenExisting(EventName);
            e.Set();
        }
        catch { /* the other instance is closing; nothing to do */ }
    }

    /// <summary>Calls back (on a thread-pool thread) whenever another launch asks us to show.</summary>
    public void OnShowRequested(Action callback) =>
        _wait = ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _wait?.Unregister(null);
        try { _mutex.ReleaseMutex(); } catch { }
        _mutex.Dispose();
        _showEvent.Dispose();
    }
}
