using SmartDesktop.Contracts;

namespace SmartDesktop.Mocks;

/// <summary>Only current versions exist in this Mock. No real migration, backup or index repair is claimed.</summary>
public sealed class MockDataMaintenance(ISnapshotStore snapshots) : IDataMaintenance
{
    public Task<Result<DataVersionInfo>> InspectVersionAsync(StoredDataKind kind, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(kind)) return Task.FromResult(Result<DataVersionInfo>.Failure(ExtensionErrors.InvalidData, "数据种类无效。"));
        var version = PreferenceGuard.VersionFor(kind);
        return Task.FromResult(Result<DataVersionInfo>.Success(new(kind, version, version, true, false), "Mock：仅当前内存版本。"));
    }
    public Task<Result<DataMigrationReport>> MigrateAsync(DataMigrationRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!request.ExplicitlyConfirmed) return Task.FromResult(Result<DataMigrationReport>.Failure(ErrorCodes.ApprovalInvalid, "数据变更需要明确确认。"));
        if (!Enum.IsDefined(request.Kind) || request.FromVersion != PreferenceGuard.VersionFor(request.Kind) || request.ToVersion != request.FromVersion)
            return Task.FromResult(Result<DataMigrationReport>.Failure(ExtensionErrors.UnsupportedVersion, "Mock没有定义非平凡迁移；不覆盖未知版本或伪造备份。"));
        return Task.FromResult(Result<DataMigrationReport>.Success(new(request.Kind, request.FromVersion, request.ToVersion, false, true, null), "Mock：当前版本，无修改。"));
    }
    public async Task<Result<IndexRebuildReport>> RebuildSnapshotIndexAsync(bool explicitlyConfirmed, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!explicitlyConfirmed) return Result<IndexRebuildReport>.Failure(ErrorCodes.ApprovalInvalid, "索引变更需要明确确认。");
        var records = await snapshots.ListSnapshotsAsync(cancellationToken);
        return records.Ok && records.Data is not null ? Result<IndexRebuildReport>.Success(new(records.Data.Count(r => r.Available),
            records.Data.Where(r => !r.Available).Select(r => r.RecordId).ToArray(), true), "Mock：仅重新枚举内存记录，不进行磁盘索引修复。")
            : Result<IndexRebuildReport>.Failure(records.Code, records.Message);
    }
}
