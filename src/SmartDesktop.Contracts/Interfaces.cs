namespace SmartDesktop.Contracts;

public interface IShellAdapter
{
    Task<Result<DesktopSnapshot>> ScanDesktopAsync(CancellationToken cancellationToken = default);
    Task<Result<ExecutionResult>> ExecutePlanAsync(LayoutPlan plan, DesktopSnapshot source,
        SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default);
    Task<Result<RestorePreview>> PrepareRestoreAsync(SnapshotRecord target, DesktopSnapshot current,
        CancellationToken cancellationToken = default);
    Task<Result<ExecutionResult>> RestoreSnapshotAsync(RestorePreview preview, DesktopSnapshot current,
        SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default);
}

public interface IPlanner
{
    Task<Result<CategoryAssignment[]>> ClassifyAsync(DesktopSnapshot snapshot,
        CategoryAssignment[] overrides, ClassificationOptions options, CancellationToken cancellationToken = default);
    Task<Result<LayoutPlan>> CreatePlanAsync(DesktopSnapshot snapshot,
        CategoryAssignment[] assignments, LayoutTemplate template, CancellationToken cancellationToken = default);
}

public interface ISnapshotStore
{
    Task<Result<SnapshotRef>> SaveSnapshotAsync(DesktopSnapshot snapshot, SnapshotKind kind,
        CancellationToken cancellationToken = default);
    Task<Result<SnapshotSummary[]>> ListSnapshotsAsync(CancellationToken cancellationToken = default);
    Task<Result<SnapshotRecord>> LoadSnapshotAsync(Guid recordId, CancellationToken cancellationToken = default);
}

public interface ITemplateStore
{
    Task<Result<Unit>> SaveTemplateAsync(LayoutTemplate template, CancellationToken cancellationToken = default);
    Task<Result<LayoutTemplate[]>> ListTemplatesAsync(CancellationToken cancellationToken = default);
    Task<Result<LayoutTemplate>> LoadTemplateAsync(string templateId, CancellationToken cancellationToken = default);
}

public interface IZonesOverlay : IAsyncDisposable
{
    Task<Result<VisualState>> ShowZonesAsync(LayoutPlan plan, VerifiedActualState actualState,
        CancellationToken cancellationToken = default);
    Task<Result<VisualState>> HideZonesAsync(CancellationToken cancellationToken = default);
}
