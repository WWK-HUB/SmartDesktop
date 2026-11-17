using System.Text.Json;
using SmartDesktop.Contracts;

namespace SmartDesktop.Storage;

public sealed partial class JsonStore
{
    private sealed record DeletionJournal(int SchemaVersion, Guid RequestId, Guid RecordId, string Checksum, bool Completed);
    private string DeletionPath(Guid id) => Path.Combine(_paths.Root, "deletions", $"deleted-{id:N}.json");
    private bool IsDeleted(Guid id) => _fs.FileExists(DeletionPath(id)); // Even a damaged tombstone fails closed.

    public Task<Result<SnapshotDeletionResult>> DeleteSnapshotAsync(SnapshotDeletionRequest request,
        CancellationToken cancellationToken = default) => GuardedAsync(async () =>
    {
        if (request is null) throw new StoreDataException(ErrorCodes.ApprovalInvalid);
        var valid = PreferenceGuard.Validate(request);
        if (!valid.Ok) throw new StoreDataException(valid.Code);
        var requestPath = Path.Combine(_paths.Root, "deletions", $"request-{request.RequestId:N}.json");
        if (_fs.FileExists(requestPath)) throw new StoreDataException(ErrorCodes.ApprovalInvalid);
        var index = await ReadIndexOrRebuildAsync(cancellationToken);
        var path = Path.Combine(_paths.Snapshots, SnapshotFileName(request.RecordId));
        if (IsDeleted(request.RecordId))
        {
            var journal = await ReadJournalAsync(request.RecordId, cancellationToken);
            if (journal.Checksum != request.ExpectedChecksum || journal.Completed)
                throw new StoreDataException(ErrorCodes.StorageCorrupt);
            if (_fs.FileExists(path))
            {
                var remaining = await InspectSnapshotFileAsync(path, request.RecordId, cancellationToken);
                if (remaining.Record?.Checksum != request.ExpectedChecksum)
                    throw new StoreDataException(ErrorCodes.StorageCorrupt, "中断后记录内容已变化，旧确认不能删除当前文件。");
            }
            // An incomplete, durable deletion may be continued only with a NEW explicit request.
        }
        else
        {
            var inspected = await InspectSnapshotFileAsync(path, request.RecordId, cancellationToken);
            if (inspected.Record is not { } record || record.Checksum != request.ExpectedChecksum ||
                index.Records.Count(e => EntryMatchesRecord(e, record)) != 1)
                throw new StoreDataException(ErrorCodes.StorageCorrupt);
        }
        cancellationToken.ThrowIfCancellationRequested();
        var pending = new DeletionJournal(1, request.RequestId, request.RecordId, request.ExpectedChecksum, false);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(pending, StorageJson);
        try
        {
            await _fs.WriteAtomicAsync(requestPath, bytes, cancellationToken);
            await RequireBytesAsync(requestPath, bytes, 4096, cancellationToken);
            // From this point, finish consistency work even if the caller cancels. On any failure the
            // marker keeps the old SnapshotRef unavailable across process restarts and index rebuilds.
            await _fs.WriteAtomicAsync(DeletionPath(request.RecordId), bytes, CancellationToken.None);
            await RequireBytesAsync(DeletionPath(request.RecordId), bytes, 4096, CancellationToken.None);
            if (_fs.FileExists(path)) _fs.Delete(path);
            if (_fs.FileExists(path)) throw new IOException("快照删除尚未完成。");
            await WriteIndexAsync(index with { UpdatedAtUtc = DateTimeOffset.UtcNow,
                Records = index.Records.Where(e => e.RecordId != request.RecordId && !IsDeleted(e.RecordId)).ToArray() }, CancellationToken.None);
            var readback = await ReadIndexAsync(CancellationToken.None);
            if (readback is null || readback.Records.Any(e => e.RecordId == request.RecordId)) throw new InvalidDataException();
            var complete = JsonSerializer.SerializeToUtf8Bytes(pending with { Completed = true }, StorageJson);
            await _fs.WriteAtomicAsync(DeletionPath(request.RecordId), complete, CancellationToken.None);
            await RequireBytesAsync(DeletionPath(request.RecordId), complete, 4096, CancellationToken.None);
            return new SnapshotDeletionResult(request.RecordId, true);
        }
        catch (Exception ex) when (IsDataFailure(ex))
        {
            // Do not label a partial transaction as an untouched failure. This status is observed
            // under the same root gate, and does not include paths or snapshot contents.
            var recordState = Presence(path);
            var markerState = Presence(DeletionPath(request.RecordId));
            throw new StoreDataException(ExtensionErrors.HistoryDeleteFailed,
                $"删除未完成：记录文件{recordState}；删除标记{markerState}；索引提交未确认。" +
                "存在删除标记时旧引用不可恢复。修复磁盘问题后，用新的明确确认重试；不要重复旧RequestId。");
        }
    }, ExtensionErrors.HistoryDeleteFailed, cancellationToken);

    private string Presence(string path)
    {
        try { return _fs.FileExists(path) ? "存在" : "不存在"; }
        catch (Exception ex) when (IsStorageFailure(ex)) { return "状态未知"; }
    }

    private async Task<DeletionJournal> ReadJournalAsync(Guid id, CancellationToken ct)
    {
        var bytes = await _fs.ReadAllBytesAsync(DeletionPath(id), 4096, ct);
        CheckJson(bytes);
        var journal = JsonSerializer.Deserialize<DeletionJournal>(bytes, StorageJson);
        if (journal is null || journal.SchemaVersion != 1 || journal.RecordId != id || journal.RequestId == Guid.Empty ||
            !PreferenceGuard.Validate(new SnapshotDeletionRequest(journal.RequestId, id, journal.Checksum, true)).Ok)
            throw new InvalidDataException();
        return journal;
    }
}
