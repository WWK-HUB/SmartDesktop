using SmartDesktop.Storage;

namespace SmartDesktop.Storage.Tests;

/// <summary>Isolated temporary root for every test; never touches the real user profile.</summary>
internal sealed class StorageTestDirectory : IDisposable
{
    public StorageTestDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "smartdesktop-storage-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public JsonStoreOptions Options(IStorageFileSystem? fileSystem = null) =>
        new() { RootPath = Path, FileSystem = fileSystem };

    public string Snapshots => System.IO.Path.Combine(Path, "snapshots");
    public string Templates => System.IO.Path.Combine(Path, "templates");
    public string Index => System.IO.Path.Combine(Path, "index.json");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>Fault injection around the real file system: no mocked success, the bytes really change on disk.</summary>
internal sealed class FaultyFileSystem(IStorageFileSystem inner) : IStorageFileSystem
{
    public Func<string, bool>? ThrowOnWriteWhen { get; init; }
    public Func<string, bool>? ThrowOnReadWhen { get; init; }
    public Func<string, bool>? CorruptAfterWriteWhen { get; init; }
    public Func<string, bool>? ThrowOnDeleteWhen { get; init; }
    public Exception WriteFailure { get; init; } = new IOException("模拟磁盘写入失败。");

    public void CreateDirectory(string path) => inner.CreateDirectory(path);
    public bool FileExists(string path) => inner.FileExists(path);
    public long GetFileLength(string path) => inner.GetFileLength(path);
    public DateTimeOffset GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(path);
    public void Delete(string path)
    {
        if (ThrowOnDeleteWhen?.Invoke(path) == true) throw new UnauthorizedAccessException("模拟删除只读记录失败。");
        inner.Delete(path);
    }
    public IReadOnlyList<string> EnumerateFiles(string directory, string searchPattern) =>
        inner.EnumerateFiles(directory, searchPattern);

    public Task<byte[]> ReadAllBytesAsync(string path, int maxBytes, CancellationToken cancellationToken) =>
        ThrowOnReadWhen?.Invoke(path) == true
            ? throw new IOException("模拟磁盘读取失败。")
            : inner.ReadAllBytesAsync(path, maxBytes, cancellationToken);

    public async Task WriteAtomicAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (ThrowOnWriteWhen?.Invoke(path) == true) throw WriteFailure;
        await inner.WriteAtomicAsync(path, content, cancellationToken);
        if (CorruptAfterWriteWhen?.Invoke(path) == true)
        {
            var corrupted = content.ToArray();
            if (corrupted.Length > 4) corrupted[^2] ^= 0xFF;
            await inner.WriteAtomicAsync(path, corrupted, cancellationToken);
        }
    }
}
