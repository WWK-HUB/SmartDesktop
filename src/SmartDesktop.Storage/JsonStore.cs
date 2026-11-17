using System.Text.Json;
using SmartDesktop.Contracts;

namespace SmartDesktop.Storage;

/// <summary>
/// D: verified JSON persistence for snapshots and templates.
/// A successful write means the file and the queryable index were both re-read and re-verified;
/// a failure never returns a reference. No user text is ever used to build a path.
/// </summary>
public sealed partial class JsonStore : ISnapshotStore, ITemplateStore, ISettingsStore, IUserRuleStore,
    ISnapshotHistoryMaintenance, IDataMaintenance
{
    private static readonly JsonSerializerOptions StorageJson = new(ContractJson.Options)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };
    private const string SnapshotPattern = "snap-*.json";
    private const string TemplatePattern = "tpl-*.json";

    private readonly SemaphoreSlim _gate;
    private readonly JsonStoreOptions _options;
    private readonly JsonStorePaths _paths;
    private readonly IStorageFileSystem _fs;

    /// <summary>Production constructor: %LOCALAPPDATA%\SmartDesktop.</summary>
    public JsonStore() : this(JsonStoreOptions.Default)
    {
    }

    /// <summary>Injected root for tests, or an explicit production root.</summary>
    public JsonStore(JsonStoreOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Validate();
        _gate = StorageGate.For(options.RootPath);
        _paths = new JsonStorePaths(_options.RootPath);
        _fs = options.FileSystem ?? new PhysicalStorageFileSystem();
    }

    public string RootPath => _paths.Root;

    public async Task<Result<SnapshotRef>> SaveSnapshotAsync(DesktopSnapshot snapshot, SnapshotKind kind,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var invalid = ValidateSnapshotForSave(snapshot, kind);
            if (invalid is not null) return Result<SnapshotRef>.Failure(ErrorCodes.SnapshotSaveFailed, invalid);

            var recordId = Guid.NewGuid();
            var savedAtUtc = DateTimeOffset.UtcNow;
            var record = new SnapshotRecord(recordId, ContractVersion.Schema, ContractJson.Clone(snapshot),
                savedAtUtc, kind, "");
            record = record with { Checksum = ContractJson.Checksum(record) };

            byte[] bytes;
            try
            {
                bytes = JsonSerializer.SerializeToUtf8Bytes(record, ContractJson.Options);
            }
            catch (JsonException ex)
            {
                return Result<SnapshotRef>.Failure(ErrorCodes.SnapshotSaveFailed, "快照无法序列化：" + ex.Message);
            }
            if (bytes.Length > _options.MaxSnapshotBytes)
                return Result<SnapshotRef>.Failure(ErrorCodes.SnapshotSaveFailed, "快照超过允许的大小上限，未写入。");

            var fileName = SnapshotFileName(recordId);
            var path = Path.Combine(_paths.Snapshots, fileName);
            try
            {
                var index = await ReadIndexOrRebuildAsync(cancellationToken);
                if (index.Records.Length >= _options.MaxSnapshots)
                    return Result<SnapshotRef>.Failure(ErrorCodes.SnapshotSaveFailed,
                        "快照数量已达到上限，请显式删除历史记录后再保存。");

                _fs.CreateDirectory(_paths.Snapshots);
                await _fs.WriteAtomicAsync(path, bytes, cancellationToken);

                var written = await InspectSnapshotFileAsync(path, recordId, cancellationToken);
                if (written.Record is null || !string.Equals(written.Record.Checksum, record.Checksum, StringComparison.Ordinal))
                {
                    TryDelete(path);
                    return Result<SnapshotRef>.Failure(ErrorCodes.SnapshotSaveFailed,
                        "保存后复读校验失败：" + (written.Reason ?? "校验和不一致"));
                }

                var entry = new SnapshotIndexEntry(recordId, fileName, record.SchemaVersion, kind, savedAtUtc,
                    snapshot.SnapshotId, record.Checksum, bytes.Length);
                var updated = index with
                {
                    UpdatedAtUtc = savedAtUtc,
                    Records = [.. index.Records, entry]
                };
                await WriteIndexAsync(updated, cancellationToken);

                var verified = await ReadIndexAsync(cancellationToken);
                if (verified is null ||
                    !verified.Records.Any(r => r.RecordId == recordId && EntryMatchesRecord(r, record)))
                {
                    TryDelete(path);
                    return Result<SnapshotRef>.Failure(ErrorCodes.SnapshotSaveFailed, "索引写入后复读校验失败。");
                }

                return Result<SnapshotRef>.Success(
                    new SnapshotRef(recordId, snapshot.SnapshotId, savedAtUtc, record.Checksum),
                    "快照已保存并通过复读校验。");
            }
            catch (OperationCanceledException)
            {
                TryDelete(path);
                throw;
            }
            catch (StoreDataException ex)
            {
                TryDelete(path);
                return Result<SnapshotRef>.Failure(ex.Code, ex.Message);
            }
            catch (Exception ex) when (IsStorageFailure(ex))
            {
                TryDelete(path);
                return Result<SnapshotRef>.Failure(ErrorCodes.SnapshotSaveFailed, "写入快照失败：" + ex.Message);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Result<SnapshotSummary[]>> ListSnapshotsAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = await ReadIndexOrRebuildAsync(cancellationToken);
            var summaries = new List<SnapshotSummary>(index.Records.Length);
            var known = new HashSet<Guid>();

            foreach (var entry in index.Records)
            {
                if (!IsConsistentEntry(entry)) continue;
                if (IsDeleted(entry.RecordId)) continue;
                known.Add(entry.RecordId);
                var inspected = await InspectSnapshotFileAsync(
                    Path.Combine(_paths.Snapshots, SnapshotFileName(entry.RecordId)), entry.RecordId, cancellationToken);
                var record = inspected.Record;
                var reason = record is null
                    ? inspected.Reason
                    : EntryMatchesRecord(entry, record) ? null : "索引校验和或元数据不一致";
                summaries.Add(new SnapshotSummary(entry.RecordId, record?.SavedAtUtc ?? entry.SavedAtUtc,
                    record?.Kind ?? entry.Kind, reason is null, reason));
            }

            foreach (var file in _fs.EnumerateFiles(_paths.Snapshots, SnapshotPattern))
            {
                if (!TryParseSnapshotFileName(Path.GetFileName(file), out var id) || known.Contains(id) || IsDeleted(id)) continue;
                var inspected = await InspectSnapshotFileAsync(file, id, cancellationToken);
                var record = inspected.Record;
                summaries.Add(new SnapshotSummary(id,
                    record?.SavedAtUtc ?? SafeLastWrite(file),
                    record?.Kind ?? SnapshotKind.Manual,
                    false,
                    inspected.Reason ?? "索引中未登记该快照"));
            }

            return Result<SnapshotSummary[]>.Success([.. summaries.OrderByDescending(s => s.SavedAtUtc)]);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (StoreDataException ex)
        {
            return Result<SnapshotSummary[]>.Failure(ex.Code, ex.Message);
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            return Result<SnapshotSummary[]>.Failure(ErrorCodes.StorageCorrupt, "读取快照目录失败：" + ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Result<SnapshotRecord>> LoadSnapshotAsync(Guid recordId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (recordId == Guid.Empty)
                return Result<SnapshotRecord>.Failure(ErrorCodes.StorageCorrupt, "记录编号为空。");
            if (IsDeleted(recordId))
                return Result<SnapshotRecord>.Failure(ErrorCodes.StorageCorrupt, "该记录已删除或删除尚未完成，不能恢复。");

            var path = Path.Combine(_paths.Snapshots, SnapshotFileName(recordId));
            var index = await ReadIndexOrRebuildAsync(cancellationToken);
            var entries = index.Records.Where(r => IsConsistentEntry(r) && r.RecordId == recordId).ToArray();
            if (entries.Length != 1)
                return Result<SnapshotRecord>.Failure(ErrorCodes.StorageCorrupt, "快照未唯一登记于有效索引。");

            var inspected = await InspectSnapshotFileAsync(path, recordId, cancellationToken);
            if (inspected.Record is null)
                return Result<SnapshotRecord>.Failure(ErrorCodes.StorageCorrupt, inspected.Reason ?? "快照不可用。");

            if (!EntryMatchesRecord(entries[0], inspected.Record))
                return Result<SnapshotRecord>.Failure(ErrorCodes.StorageCorrupt, "快照与索引内容不一致。");
            return Result<SnapshotRecord>.Success(ContractJson.Clone(inspected.Record), "快照已读取并通过校验。");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (StoreDataException ex)
        {
            return Result<SnapshotRecord>.Failure(ex.Code, ex.Message);
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            return Result<SnapshotRecord>.Failure(ErrorCodes.StorageCorrupt, "读取快照失败：" + ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string? ValidateSnapshotForSave(DesktopSnapshot snapshot, SnapshotKind kind)
    {
        if (!Enum.IsDefined(kind)) return "快照类型无效。";
        if (snapshot.SchemaVersion != ContractVersion.Schema) return $"不支持的快照版本 {snapshot.SchemaVersion}。";
        if (snapshot.SnapshotId == Guid.Empty) return "快照编号为空。";
        if (snapshot.Items is null || snapshot.Grid?.Display is null || snapshot.Warnings is null ||
            snapshot.Items.Any(i => i is null || string.IsNullOrWhiteSpace(i.ItemId) || i.DisplayName is null || !Enum.IsDefined(i.Kind)))
            return "快照缺少图标、身份或网格。";
        if (snapshot.Items.Select(i => i.ItemId).Distinct(StringComparer.Ordinal).Count() != snapshot.Items.Length)
            return "快照中的图标编号重复。";
        if (string.IsNullOrEmpty(snapshot.Fingerprint) ||
            !string.Equals(snapshot.Fingerprint, ContractJson.ComputeFingerprint(snapshot), StringComparison.Ordinal))
            return "快照指纹与内容不一致。";
        return null;
    }

    private static bool EntryMatchesRecord(SnapshotIndexEntry entry, SnapshotRecord record) =>
        IsConsistentEntry(entry) && entry.RecordId == record.RecordId && entry.Checksum == record.Checksum &&
        entry.SourceSnapshotId == record.Snapshot.SnapshotId && entry.Kind == record.Kind &&
        entry.SchemaVersion == record.SchemaVersion && entry.SavedAtUtc == record.SavedAtUtc;

    private static bool IsConsistentEntry(SnapshotIndexEntry entry) =>
        entry is not null && entry.RecordId != Guid.Empty &&
        string.Equals(entry.FileName, SnapshotFileName(entry.RecordId), StringComparison.Ordinal);

    private static string SnapshotFileName(Guid recordId) => "snap-" + recordId.ToString("N") + ".json";

    private static bool TryParseSnapshotFileName(string fileName, out Guid recordId)
    {
        recordId = default;
        if (!fileName.StartsWith("snap-", StringComparison.Ordinal) ||
            !fileName.EndsWith(".json", StringComparison.Ordinal)) return false;
        var hex = fileName.AsSpan(5, fileName.Length - 5 - ".json".Length);
        return hex.Length == 32 && Guid.TryParseExact(hex, "N", out recordId);
    }

    private DateTimeOffset SafeLastWrite(string path)
    {
        try
        {
            return _fs.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            return DateTimeOffset.UtcNow;
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            if (_fs.FileExists(path)) _fs.Delete(path);
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
        }
    }

    private static bool IsStorageFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidDataException;
}
