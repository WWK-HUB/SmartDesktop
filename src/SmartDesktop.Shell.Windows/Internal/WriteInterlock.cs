using System.Text;
using SmartDesktop.Contracts;

namespace SmartDesktop.Shell.Windows;

/// <summary>Persists a pending write across adapter and process lifetimes. Contains only a trace ID.</summary>
internal sealed class WriteInterlock(string path)
{
    internal static WriteInterlock ForCurrentUser() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SmartDesktop", "shell-write.pending"));

    internal ShellWriteOutcome Run(WriteAttempt attempt, Func<ShellWriteOutcome> write)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (Read(file) is { } pending)
        {
            throw new PendingShellWriteException(pending);
        }

        file.Write(Encoding.ASCII.GetBytes(attempt.TraceId));
        file.Flush(flushToDisk: true);
        try
        {
            return write();
        }
        finally
        {
            if (!attempt.Sent)
            {
                Clear(file);
            }
        }
    }

    internal string? ReadPending()
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return Read(file);
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    internal bool TryClear(string traceId)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        if (!string.Equals(Read(file), traceId, StringComparison.Ordinal))
        {
            return false;
        }

        Clear(file);
        return true;
    }

    private static string? Read(FileStream file)
    {
        if (file.Length == 0) return null;
        if (file.Length != 32) throw new InvalidDataException("Shell 写入锁记录损坏。");
        Span<byte> bytes = stackalloc byte[32];
        file.ReadExactly(bytes);
        var traceId = Encoding.ASCII.GetString(bytes);
        return PreferenceGuard.ValidTraceId(traceId) ? traceId
            : throw new InvalidDataException("Shell 写入锁记录损坏。");
    }

    private static void Clear(FileStream file)
    {
        file.SetLength(0);
        file.Flush(flushToDisk: true);
    }
}

internal sealed class PendingShellWriteException(string traceId) : InvalidOperationException
{
    internal string TraceId { get; } = traceId;
}
