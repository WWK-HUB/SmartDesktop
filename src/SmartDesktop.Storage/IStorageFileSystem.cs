namespace SmartDesktop.Storage;

/// <summary>
/// D: minimal file operations used by the JSON store. Production uses <see cref="PhysicalStorageFileSystem"/>;
/// tests inject a decorator to prove failure handling without touching real user data.
/// </summary>
public interface IStorageFileSystem
{
    void CreateDirectory(string path);
    bool FileExists(string path);
    long GetFileLength(string path);
    DateTimeOffset GetLastWriteTimeUtc(string path);

    /// <summary>Reads at most <paramref name="maxBytes"/>; a larger file is reported as invalid data.</summary>
    Task<byte[]> ReadAllBytesAsync(string path, int maxBytes, CancellationToken cancellationToken);

    /// <summary>Writes a sibling temporary file, flushes it to disk and only then replaces the destination.</summary>
    Task WriteAtomicAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    void Delete(string path);
    IReadOnlyList<string> EnumerateFiles(string directory, string searchPattern);
}
