using SmartDesktop.Contracts;

namespace SmartDesktop.Storage;

/// <summary>D implements verified JSON persistence here. No file is written by this placeholder.</summary>
public sealed class JsonStore : ISnapshotStore, ITemplateStore
{
    private static Task<Result<T>> Pending<T>() => Task.FromResult(Result<T>.Failure(ErrorCodes.NotImplemented, "D：真实 JSON 持久化尚待实现。"));
    public Task<Result<SnapshotRef>> SaveSnapshotAsync(DesktopSnapshot snapshot, SnapshotKind kind,
        CancellationToken cancellationToken = default) => Pending<SnapshotRef>();
    public Task<Result<SnapshotSummary[]>> ListSnapshotsAsync(CancellationToken cancellationToken = default) => Pending<SnapshotSummary[]>();
    public Task<Result<SnapshotRecord>> LoadSnapshotAsync(Guid recordId, CancellationToken cancellationToken = default) => Pending<SnapshotRecord>();
    public Task<Result<Unit>> SaveTemplateAsync(LayoutTemplate template, CancellationToken cancellationToken = default) => Pending<Unit>();
    public Task<Result<LayoutTemplate[]>> ListTemplatesAsync(CancellationToken cancellationToken = default) => Pending<LayoutTemplate[]>();
    public Task<Result<LayoutTemplate>> LoadTemplateAsync(string templateId, CancellationToken cancellationToken = default) => Pending<LayoutTemplate>();
}
