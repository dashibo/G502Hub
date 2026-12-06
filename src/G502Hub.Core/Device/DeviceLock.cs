namespace G502Hub.Core.Device;

/// <summary>
/// Keeps other G502 Hub processes (app and CLI) off the mouse during a multi-request
/// sequence. A named mutex is re-entrant on the owning thread, so nested sequences work.
/// </summary>
public static class DeviceLock
{
    private static readonly Mutex Mutex = new(false, @"Local\G502Hub.Device");

    public static IDisposable Acquire(int timeoutMs = 10_000)
    {
        try
        {
            if (!Mutex.WaitOne(timeoutMs))
                throw new IOException(L("Ein anderes Programm arbeitet gerade mit der Maus; bitte erneut versuchen."));
        }
        catch (AbandonedMutexException)
        {
            // The previous owner died mid-sequence; we own it now
        }
        return new Releaser();
    }

    private sealed class Releaser : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done) return;
            _done = true;
            Mutex.ReleaseMutex();
        }
    }
}
