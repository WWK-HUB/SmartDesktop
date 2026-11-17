using System.Collections.Concurrent;

namespace SmartDesktop.Storage;

// All store/log instances in this process share a root lock, including readers and maintenance.
internal static class StorageGate
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);
    public static SemaphoreSlim For(string root) => Gates.GetOrAdd(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)),
        _ => new SemaphoreSlim(1, 1));
}
