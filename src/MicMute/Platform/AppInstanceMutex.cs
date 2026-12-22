using System;
using System.Threading;

namespace MicMute;

internal sealed class AppInstanceMutex : IDisposable
{
    private Mutex? _mutex;

    private AppInstanceMutex(Mutex mutex) => _mutex = mutex;

    public bool IsOwned => _mutex != null;

    /// <summary>Returns null when another instance is running, including one this process may not open.</summary>
    public static AppInstanceMutex? TryAcquire(string name)
    {
        Mutex mutex;
        bool createdNew;
        try { mutex = new Mutex(initiallyOwned: true, name, out createdNew); }
        catch (UnauthorizedAccessException) { return null; } // held by an administrator instance
        if (createdNew) return new AppInstanceMutex(mutex);
        mutex.Dispose();
        return null;
    }

    public void Dispose()
    {
        Mutex? mutex = _mutex;
        if (mutex == null) return;
        _mutex = null;
        try { mutex.ReleaseMutex(); }
        catch (ApplicationException ex) { DiagnosticLogger.LogError("AppInstanceMutex release failed", ex); }
        finally { mutex.Dispose(); }
    }
}
