using System.Text.Json;
using SmartDesktop.Contracts;

namespace SmartDesktop.Storage;

/// <summary>Bounded, allowlisted diagnostics. Never deletes or opens snapshot files.</summary>
public sealed class LocalDiagnosticLog : IDiagnosticLog
{
    private readonly string _directory;
    private readonly IStorageFileSystem _fs;
    private readonly SemaphoreSlim _gate;
    private readonly int _maxBytes;
    private readonly int _files;
    private static readonly JsonSerializerOptions Json = new(ContractJson.Options)
    { RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true };
    private sealed record LogDocument(int SchemaVersion, DiagnosticEvent[] Events);

    public LocalDiagnosticLog(JsonStoreOptions? options = null, int maxFileBytes = 1024 * 1024, int retainedFiles = 5)
    {
        options = (options ?? JsonStoreOptions.Default).Validate();
        if (maxFileBytes < 512 || maxFileBytes > 16 * 1024 * 1024 || retainedFiles is < 1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(maxFileBytes));
        _directory = Path.Combine(options.RootPath, "logs");
        _fs = options.FileSystem ?? new PhysicalStorageFileSystem();
        _gate = StorageGate.For(options.RootPath);
        _maxBytes = maxFileBytes;
        _files = retainedFiles;
    }

    public async Task<Result<Unit>> WriteAsync(DiagnosticEvent entry, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (entry is null) return Result<Unit>.Failure(ExtensionErrors.InvalidData, "诊断事件为空。");
        var valid = PreferenceGuard.Validate(entry);
        if (!valid.Ok) return valid;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var events = await ReadFileAsync(0, cancellationToken);
            var bytes = Encode([.. events, entry]);
            if (bytes.Length > _maxBytes)
            {
                bytes = Encode([entry]);
                if (bytes.Length > _maxBytes) throw new InvalidDataException();
                // Only these numbered log segments are owned by rotation. Copy atomically before
                // replacing current; an interrupted rotation can duplicate events but not invent success.
                for (var n = _files - 1; n > 0; n--)
                {
                    var previous = await ReadFileAsync(n - 1, cancellationToken);
                    if (previous.Length > 0) await WriteVerifiedAsync(n, Encode(previous), cancellationToken);
                }
            }
            await WriteVerifiedAsync(0, bytes, cancellationToken);
            return Result<Unit>.Success(new(), traceId: entry.TraceId);
        }
        catch (Exception ex) when (Failure(ex))
        { return Result<Unit>.Failure(ExtensionErrors.DiagnosticWriteFailed, "诊断写入失败；业务结果与备份状态不受此返回值替代。", entry.TraceId); }
        finally { _gate.Release(); }
    }

    public Task<Result<DiagnosticEvent[]>> ReadTraceAsync(string traceId, CancellationToken cancellationToken = default) =>
        PreferenceGuard.ValidTraceId(traceId) ? ReadAsync(traceId, cancellationToken) :
            Task.FromResult(Result<DiagnosticEvent[]>.Failure(ExtensionErrors.InvalidData, "traceId格式无效。"));

    // D-local export entry point, not a new shared interface. Caller explicitly requests export and
    // chooses where to save these reserialized DTOs; arbitrary file bytes are never exported.
    public Task<Result<DiagnosticEvent[]>> ExportAsync(bool explicitlyConfirmed, CancellationToken cancellationToken = default) =>
        explicitlyConfirmed ? ReadAsync(null, cancellationToken) :
            Task.FromResult(Result<DiagnosticEvent[]>.Failure(ErrorCodes.ApprovalInvalid, "导出需用户明确操作。"));

    private async Task<Result<DiagnosticEvent[]>> ReadAsync(string? trace, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var all = new List<DiagnosticEvent>();
            for (var n = _files - 1; n >= 0; n--) all.AddRange(await ReadFileAsync(n, ct));
            return Result<DiagnosticEvent[]>.Success(all.Where(e => trace is null || e.TraceId == trace)
                .Distinct().OrderBy(e => e.TimestampUtc).ToArray());
        }
        catch (Exception ex) when (Failure(ex))
        { return Result<DiagnosticEvent[]>.Failure(ErrorCodes.StorageCorrupt, "诊断文件损坏、版本不支持或不可读；不导出原始内容。"); }
        finally { _gate.Release(); }
    }

    private async Task<DiagnosticEvent[]> ReadFileAsync(int index, CancellationToken ct)
    {
        var path = FilePath(index);
        if (!_fs.FileExists(path)) return [];
        var bytes = await _fs.ReadAllBytesAsync(path, _maxBytes, ct);
        return ValidateBytes(bytes);
    }

    internal static DiagnosticEvent[] ValidateBytes(byte[] bytes)
    {
        JsonStore.CheckJson(bytes);
        var log = JsonSerializer.Deserialize<LogDocument>(bytes, Json);
        if (log is null || log.SchemaVersion != ExtensionVersion.Schema || log.Events is null ||
            log.Events.Any(e => e is null || !PreferenceGuard.Validate(e).Ok)) throw new InvalidDataException();
        return log.Events;
    }

    private async Task WriteVerifiedAsync(int index, byte[] bytes, CancellationToken ct)
    {
        await _fs.WriteAtomicAsync(FilePath(index), bytes, ct);
        var actual = await _fs.ReadAllBytesAsync(FilePath(index), _maxBytes, ct);
        if (!bytes.AsSpan().SequenceEqual(actual)) throw new InvalidDataException();
    }
    private string FilePath(int index) => Path.Combine(_directory, $"diagnostics-{index}.json");
    private static byte[] Encode(DiagnosticEvent[] events) => JsonSerializer.SerializeToUtf8Bytes(new LogDocument(1, events), Json);
    private static bool Failure(Exception ex) => ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or System.Security.SecurityException;
}
