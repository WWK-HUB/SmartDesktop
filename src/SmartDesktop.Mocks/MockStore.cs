using SmartDesktop.Contracts;

namespace SmartDesktop.Mocks;

/// <summary>In-memory store. No disk persistence. D will implement a real JSON store.</summary>
public sealed class MockStore : ISnapshotStore, ITemplateStore, ISnapshotHistoryMaintenance
{
    private readonly Dictionary<Guid, SnapshotRecord> _records = [];
    private readonly HashSet<Guid> _deleteRequests = [];
    public bool FailDelete { get; set; }
    private readonly Dictionary<string, LayoutTemplate> _templates = new(StringComparer.Ordinal)
    {
        ["demo-left-blocks"] = DemoFixture.Template()
    };
    public bool FailSave { get; set; }
    public int SaveCalls { get; private set; }

    public Task<Result<SnapshotRef>> SaveSnapshotAsync(DesktopSnapshot snapshot, SnapshotKind kind,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SaveCalls++;
        if (FailSave) return Task.FromResult(Result<SnapshotRef>.Failure(ErrorCodes.SnapshotSaveFailed, "模拟保存失败。"));
        var record = new SnapshotRecord(Guid.NewGuid(), 2, ContractJson.Clone(snapshot), DateTimeOffset.UtcNow, kind, "");
        record = record with { Checksum = ContractJson.Checksum(record with { Checksum = "" }) };
        _records.Add(record.RecordId, record);
        return Task.FromResult(Result<SnapshotRef>.Success(new(record.RecordId, snapshot.SnapshotId, record.SavedAtUtc, record.Checksum),
            "仅保存在内存，关闭演示即丢失。"));
    }

    public Task<Result<SnapshotSummary[]>> ListSnapshotsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Result<SnapshotSummary[]>.Success(_records.Values.OrderByDescending(r => r.SavedAtUtc)
            .Select(r => new SnapshotSummary(r.RecordId, r.SavedAtUtc, r.Kind, Valid(r), Valid(r) ? null : "校验失败")).ToArray()));
    }

    public Task<Result<SnapshotRecord>> LoadSnapshotAsync(Guid recordId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_records.TryGetValue(recordId, out var record) && Valid(record)
            ? Result<SnapshotRecord>.Success(ContractJson.Clone(record))
            : Result<SnapshotRecord>.Failure(ErrorCodes.StorageCorrupt, "演示记录不存在或损坏。"));
    }

    public void CorruptForTest(Guid id) => _records[id] = _records[id] with { Checksum = "corrupt" };
    public Task<Result<SnapshotDeletionResult>> DeleteSnapshotAsync(SnapshotDeletionRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var valid = PreferenceGuard.Validate(request);
        if (!valid.Ok) return Task.FromResult(Result<SnapshotDeletionResult>.Failure(valid.Code, valid.Message));
        if (_deleteRequests.Contains(request.RequestId))
            return Task.FromResult(Result<SnapshotDeletionResult>.Failure(ErrorCodes.ApprovalInvalid, "删除确认已使用。"));
        if (!_records.TryGetValue(request.RecordId, out var record) || !Valid(record) || record.Checksum != request.ExpectedChecksum)
            return Task.FromResult(Result<SnapshotDeletionResult>.Failure(ErrorCodes.StorageCorrupt, "指定记录不存在、损坏或已改变；未删除。"));
        if (FailDelete) return Task.FromResult(Result<SnapshotDeletionResult>.Failure(ExtensionErrors.HistoryDeleteFailed, "模拟删除失败；记录保持不变。"));
        _deleteRequests.Add(request.RequestId);
        _records.Remove(request.RecordId);
        return Task.FromResult(Result<SnapshotDeletionResult>.Success(new(request.RecordId, true), "Mock：仅删除指定内存快照。"));
    }
    private static bool Valid(SnapshotRecord record) => record.SchemaVersion == 2 &&
        record.Checksum == ContractJson.Checksum(record with { Checksum = "" });

    public Task<Result<Unit>> SaveTemplateAsync(LayoutTemplate template, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _templates[template.TemplateId] = ContractJson.Clone(template);
        return Task.FromResult(Result<Unit>.Success(new Unit()));
    }
    public Task<Result<LayoutTemplate[]>> ListTemplatesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<LayoutTemplate[]>.Success(_templates.Values.Select(ContractJson.Clone).ToArray()));
    public Task<Result<LayoutTemplate>> LoadTemplateAsync(string templateId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_templates.TryGetValue(templateId, out var t) ? Result<LayoutTemplate>.Success(ContractJson.Clone(t)) :
            Result<LayoutTemplate>.Failure(ErrorCodes.StorageCorrupt, "模板不存在。"));
}
