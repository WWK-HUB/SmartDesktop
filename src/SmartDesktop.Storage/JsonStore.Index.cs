using System.Text.Json;
using SmartDesktop.Contracts;

namespace SmartDesktop.Storage;

public sealed partial class JsonStore
{
    private const int IndexSchemaVersion = 1;

    private async Task<SnapshotIndexDocument> ReadIndexOrRebuildAsync(CancellationToken cancellationToken) =>
        await ReadIndexAsync(cancellationToken) ?? await RebuildIndexAsync(cancellationToken);

    /// <summary>Returns null when the index is missing or not trustworthy; callers then rebuild read-only.</summary>
    private async Task<SnapshotIndexDocument?> ReadIndexAsync(CancellationToken cancellationToken)
    {
        if (!_fs.FileExists(_paths.Index)) return null;
        try
        {
            if (_fs.GetFileLength(_paths.Index) > _options.MaxIndexBytes) return null;
            var bytes = await _fs.ReadAllBytesAsync(_paths.Index, _options.MaxIndexBytes, cancellationToken);
            CheckJson(bytes);
            RequireKnownIndexVersion(bytes);
            var document = JsonSerializer.Deserialize<SnapshotIndexDocument>(bytes, StorageJson);
            return document is { IndexSchemaVersion: IndexSchemaVersion, Records: not null } &&
                document.Records.All(r => r is not null) &&
                document.Records.Select(r => r.RecordId).Distinct().Count() == document.Records.Length ? document : null;
        }
        catch (StoreDataException) { throw; }
        catch (Exception ex) when (ex is JsonException || IsStorageFailure(ex))
        {
            return null;
        }
    }

    /// <summary>Read-only repair: the snapshot directory is the source of truth, index.json is not rewritten here.</summary>
    private async Task<SnapshotIndexDocument> RebuildIndexAsync(CancellationToken cancellationToken)
    {
        var entries = new List<SnapshotIndexEntry>();
        foreach (var file in _fs.EnumerateFiles(_paths.Snapshots, SnapshotPattern))
        {
            if (!TryParseSnapshotFileName(Path.GetFileName(file), out var recordId)) continue;
            if (IsDeleted(recordId)) continue;
            var inspected = await InspectSnapshotFileAsync(file, recordId, cancellationToken);
            if (inspected.Record is not { } record) continue;
            long length;
            try
            {
                length = _fs.GetFileLength(file);
            }
            catch (Exception ex) when (IsStorageFailure(ex))
            {
                continue;
            }
            entries.Add(new SnapshotIndexEntry(record.RecordId, SnapshotFileName(recordId), record.SchemaVersion,
                record.Kind, record.SavedAtUtc, record.Snapshot.SnapshotId, record.Checksum, length));
        }
        return new SnapshotIndexDocument(IndexSchemaVersion, DateTimeOffset.UtcNow,
            [.. entries.OrderBy(e => e.SavedAtUtc)]);
    }

    private async Task WriteIndexAsync(SnapshotIndexDocument document, CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document, ContractJson.Options);
        if (bytes.Length > _options.MaxIndexBytes)
            throw new InvalidDataException("索引超过允许的大小上限。");
        if (_fs.FileExists(_paths.Index))
            RequireKnownIndexVersion(await _fs.ReadAllBytesAsync(_paths.Index, _options.MaxIndexBytes, cancellationToken));
        await CommitVerifiedAsync(_paths.Index, bytes, _options.MaxIndexBytes, cancellationToken);
    }

    /// <summary>
    /// Reads one snapshot file and re-verifies identity, version, checksum and fingerprint.
    /// A damaged file yields a reason instead of a record, so no empty layout can be restored.
    /// </summary>
    private async Task<(SnapshotRecord? Record, string? Reason)> InspectSnapshotFileAsync(string path,
        Guid expectedRecordId, CancellationToken cancellationToken)
    {
        if (!_fs.FileExists(path)) return (null, "快照文件缺失");

        byte[] bytes;
        try
        {
            if (_fs.GetFileLength(path) > _options.MaxSnapshotBytes) return (null, "快照文件超过大小上限");
            bytes = await _fs.ReadAllBytesAsync(path, _options.MaxSnapshotBytes, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return (null, "快照文件超过大小上限");
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            return (null, "快照文件无法读取");
        }

        SnapshotRecord? record;
        try
        {
            CheckJson(bytes);
            record = JsonSerializer.Deserialize<SnapshotRecord>(bytes, StorageJson);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            return (null, "快照 JSON 损坏");
        }
        if (record is null) return (null, "快照 JSON 为空");
        if (record.SchemaVersion != ContractVersion.Schema) return (null, $"不支持的快照版本 {record.SchemaVersion}");
        if (record.RecordId == Guid.Empty || record.RecordId != expectedRecordId) return (null, "记录编号与文件不一致");
        if (!string.Equals(record.Checksum, ContractJson.Checksum(record with { Checksum = "" }), StringComparison.Ordinal))
            return (null, "快照校验和不匹配");
        if (record.Snapshot is null || ValidateSnapshotForSave(record.Snapshot, record.Kind) is not null)
            return (null, "快照结构、版本或指纹无效");
        if (!string.Equals(record.Snapshot.Fingerprint, ContractJson.ComputeFingerprint(record.Snapshot),
                StringComparison.Ordinal))
            return (null, "快照指纹不一致");
        return (record, null);
    }
}
