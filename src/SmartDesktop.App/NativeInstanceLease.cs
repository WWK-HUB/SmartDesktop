using System.Security.Principal;

namespace SmartDesktop.App;

/// <summary>One production instance per Windows user, including separate interactive sessions.</summary>
internal sealed class NativeInstanceLease : IDisposable
{
    private readonly Mutex _mutex;
    private bool _released;

    private NativeInstanceLease(Mutex mutex) => _mutex = mutex;

    internal static NativeInstanceLease? TryAcquire()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User?.Value ?? throw new InvalidOperationException("无法确定当前 Windows 用户。");
        return TryAcquire($@"Global\SmartDesktop.Native.{sid}");
    }

    internal static NativeInstanceLease? TryAcquire(string name)
    {
        var mutex = new Mutex(false, name);
        try
        {
            try
            {
                if (mutex.WaitOne(0)) return new NativeInstanceLease(mutex);
            }
            catch (AbandonedMutexException)
            {
                // Ownership is granted. B's persistent write interlock determines recovery separately.
                return new NativeInstanceLease(mutex);
            }
        }
        catch
        {
            mutex.Dispose();
            throw;
        }
        mutex.Dispose();
        return null;
    }

    public void Dispose()
    {
        if (_released) return;
        _released = true;
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
