using System.IO;
using System.Security.Cryptography;

namespace SmartDesktop.App;

internal static class DesktopVerifiedCopy
{
    internal static void CheckDirectories(string path)
    {
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            if (DesktopArchive.Attributes(current) is { } attributes &&
                ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Offline)) != FileAttributes.Directory))
                throw new IOException("目录包含链接、联机占位项目或无法使用的路径。");
        }
    }

    internal static bool IsPlainFile(string path) => DesktopArchive.Attributes(path) is { } attributes &&
        (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Offline)) == 0;

    internal static string HashFile(string path)
    {
        if (!IsPlainFile(path)) throw new IOException($"无法读取「{Path.GetFileName(path)}」的本机文件内容。");
        using var source = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(source));
    }

    internal static bool Matches(string path, string hash)
        => IsPlainFile(path) && StringComparer.OrdinalIgnoreCase.Equals(HashFile(path), hash);

    internal static FileStream OpenVerifiedBackup(string path, string hash)
    {
        CheckDirectories(Path.GetDirectoryName(path)!);
        if (!IsPlainFile(path)) throw new IOException("找不到可用的快捷方式备份。");
        var backup = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (!StringComparer.OrdinalIgnoreCase.Equals(hash, Convert.ToHexString(SHA256.HashData(backup))))
                throw new IOException("快捷方式备份在搬移前发生变化。请重新检查。");
            return backup;
        }
        catch
        {
            backup.Dispose();
            throw;
        }
    }

    /// <summary>Publish a verified copy by renaming on the destination volume. Keep the source in place.</summary>
    internal static void Publish(string source, string destination, string? expectedHash = null)
    {
        var folder = Path.GetDirectoryName(destination)!;
        CheckDirectories(Path.GetDirectoryName(source)!);
        CheckDirectories(folder);
        var sourceAttributes = ReadCopyAttributes(source);
        var directory = sourceAttributes.HasFlag(FileAttributes.Directory);
        if (expectedHash is not null && directory)
            throw new IOException("快捷方式备份指向文件夹。");
        if (directory && (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase) ||
            destination.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("目标位置不能位于待恢复的文件夹内部。");

        if (DesktopArchive.Attributes(destination) is { } existing)
        {
            if (expectedHash is not null && !Matches(source, expectedHash))
                throw new IOException("快捷方式内容与此次确认的备份不一致。请重新检查。");
            var existingDirectory = (existing & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Offline)) ==
                FileAttributes.Directory;
            var equal = directory ? existingDirectory && SameTree(ReadTree(source, null), ReadTree(destination, null)) :
                IsPlainFile(destination) && Matches(destination, expectedHash ?? HashFile(source));
            if (!equal) throw new IOException($"目标位置已有「{Path.GetFileName(destination)}」。请选择其他位置。");
            return;
        }

        Directory.CreateDirectory(folder);
        CheckDirectories(folder);
        var staging = Path.Combine(folder, $".smartdesktop-{Guid.NewGuid():N}.tmp");
        try
        {
            if (directory)
            {
                var copied = ReadTree(source, staging);
                if (!SameTree(copied, ReadTree(source, null)))
                    throw new IOException("复制期间项目发生变化。请关闭正在修改该项目的程序后重试。");
                CheckDirectories(folder);
                Directory.Move(staging, destination);
            }
            else
            {
                _ = CopyFile(source, staging, expectedHash);
                CheckDirectories(folder);
                File.Move(staging, destination);
            }
        }
        finally
        {
            // A failed copy may leave a staging entry; the source and published destination are never cleaned here.
            try
            {
                CheckDirectories(folder);
                if (DesktopArchive.Attributes(staging) is { } attributes && !attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    if (attributes.HasFlag(FileAttributes.Directory)) Directory.Delete(staging, recursive: true);
                    else File.Delete(staging);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private static FileAttributes ReadCopyAttributes(string path)
    {
        if (DesktopArchive.Attributes(path) is not { } attributes ||
            (attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
            throw new IOException($"无法复制「{Path.GetFileName(path)}」。请检查路径、链接或联机占位项目。");
        return attributes;
    }

    private static string CopyFile(string source, string staging, string? expectedHash)
    {
        if (!IsPlainFile(source)) throw new IOException("待复制的文件已变更。");
        using var reader = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        var hash = Convert.ToHexString(SHA256.HashData(reader));
        if (expectedHash is not null && !StringComparer.OrdinalIgnoreCase.Equals(expectedHash, hash))
            throw new IOException("快捷方式内容与此次确认的备份不一致。请重新检查。");
        File.Copy(source, staging);
        var attributes = File.GetAttributes(staging);
        if (attributes.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(staging, attributes & ~FileAttributes.ReadOnly);
        using (var copy = File.Open(staging, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            copy.Flush(flushToDisk: true);
            if (!StringComparer.OrdinalIgnoreCase.Equals(hash, Convert.ToHexString(SHA256.HashData(copy))))
                throw new IOException("复制校验失败，原件已保留。");
        }
        if (attributes.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(staging, attributes);
        return hash;
    }

    private static Dictionary<string, string?> ReadTree(string source, string? staging)
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        var remaining = new Stack<string>();
        remaining.Push(source);
        while (remaining.TryPop(out var directory))
        {
            _ = ReadCopyAttributes(directory);
            if (staging is not null)
                Directory.CreateDirectory(Path.Combine(staging, Path.GetRelativePath(source, directory)));
            foreach (var child in Directory.EnumerateFileSystemEntries(directory))
            {
                var relative = Path.GetRelativePath(source, child);
                var isDirectory = ReadCopyAttributes(child).HasFlag(FileAttributes.Directory);
                result.Add(relative, isDirectory ? null : staging is null ? HashFile(child) : CopyFile(child, Path.Combine(staging, relative), null));
                if (isDirectory) remaining.Push(child);
            }
        }
        return result;
    }

    private static bool SameTree(Dictionary<string, string?> first, Dictionary<string, string?> second)
        => first.Count == second.Count && first.All(pair => second.TryGetValue(pair.Key, out var hash) && pair.Value == hash);
}
