using System.Collections.Concurrent;
using G502Hub.Core.Device;
using G502Hub.Core.Onboard;

namespace G502Hub.Core.Services;

/// <summary>
/// Owns the one connection to the mouse for the app. Every device call runs on a single
/// worker thread (the cross-process lock is thread-affine), and the first write of a
/// session is preceded by a full backup.
/// </summary>
public sealed class DeviceSession : IDisposable
{
    private readonly BlockingCollection<Action> _work = new();
    private readonly Thread _thread;
    private G502? _dev;
    private bool _backedUp;

    public string? LastBackupPath { get; private set; }

    public event Action<ushort>? ProfileChanged;
    public event Action<int>? DpiIndexChanged;
    /// <summary>Raised with the mask of held buttons (bit = slot) while the button spy runs.</summary>
    public event Action<ushort>? ButtonsChanged;
    public event Action<Exception>? Disconnected;

    public DeviceSession()
    {
        _thread = new Thread(() => { foreach (var a in _work.GetConsumingEnumerable()) a(); })
        {
            IsBackground = true,
            Name = "G502 device",
        };
        _thread.Start();
    }

    public bool IsConnected => _dev is not null;

    public Task ConnectAsync() => RunAsync(() =>
    {
        _dev?.Dispose();
        _dev = G502.Open();
        _dev.ProfileChanged += s => ProfileChanged?.Invoke(s);
        _dev.DpiIndexChanged += i => DpiIndexChanged?.Invoke(i);
        _dev.ButtonMaskChanged += m => ButtonsChanged?.Invoke(m);
        _dev.Disconnected += e =>
        {
            _work.Add(() => { _dev?.Dispose(); _dev = null; });
            Disconnected?.Invoke(e);
        };
        // Resolve the feature indexes the event handler needs
        _dev.Hidpp.FeatureIndex(G502.OnboardProfiles);
        _dev.Hidpp.FeatureIndex(G502.ButtonSpy);
        return true;
    });

    /// <summary>Make this session's backup now (queued on the worker), so the first save is fast.</summary>
    public Task<string?> EnsureBackupAsync() => RunAsync(() =>
    {
        EnsureBackup(_dev ?? throw new InvalidOperationException(L("Maus nicht verbunden")));
        return LastBackupPath;
    });

    /// <summary>Run a read-only device call on the worker thread.</summary>
    public Task<T> RunAsync<T>(Func<G502, T> call) => RunAsync(() =>
        call(_dev ?? throw new InvalidOperationException(L("Maus nicht verbunden"))));

    /// <summary>Run a call that writes to the mouse; makes the session backup first.</summary>
    public Task<T> WriteAsync<T>(Func<G502, T> call) => RunAsync(() =>
    {
        var dev = _dev ?? throw new InvalidOperationException(L("Maus nicht verbunden"));
        EnsureBackup(dev);
        return call(dev);
    });

    public Task WriteAsync(Action<G502> call) => WriteAsync(d => { call(d); return true; });

    public Task<string> BackupNowAsync() => RunAsync(() =>
    {
        var dev = _dev ?? throw new InvalidOperationException(L("Maus nicht verbunden"));
        LastBackupPath = BackupService.Save(BackupService.Dump(dev));
        _backedUp = true;
        return LastBackupPath;
    });

    private void EnsureBackup(G502 dev)
    {
        if (_backedUp) return;
        LastBackupPath = BackupService.Save(BackupService.Dump(dev));
        _backedUp = true;
    }

    private Task<T> RunAsync<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Add(() =>
        {
            try { tcs.SetResult(f()); }
            catch (Exception e) { tcs.SetException(e); }
        });
        return tcs.Task;
    }

    public void Dispose()
    {
        _work.Add(() => { _dev?.Dispose(); _dev = null; });
        _work.CompleteAdding();
        _thread.Join(10_000); // let a running write finish
    }
}
