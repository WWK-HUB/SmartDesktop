using SmartDesktop.Contracts;

namespace SmartDesktop.Shell.Windows;

/// <summary>B owns this adapter. G1/G2 are not yet run. No COM or write implementation.</summary>
public sealed class WindowsShellAdapter : IShellAdapter
{
    private static Task<Result<T>> Unavailable<T>() => Task.FromResult(Result<T>.Failure(
        ErrorCodes.NotImplemented, "真实 Windows Shell 尚未实现；请先完成 B-G1/B-G2，默认使用 Mock。"));
    public Task<Result<DesktopSnapshot>> ScanDesktopAsync(CancellationToken cancellationToken = default) => Unavailable<DesktopSnapshot>();
    public Task<Result<ExecutionResult>> ExecutePlanAsync(LayoutPlan plan, DesktopSnapshot source,
        SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default) => Unavailable<ExecutionResult>();
    public Task<Result<RestorePreview>> PrepareRestoreAsync(SnapshotRecord target, DesktopSnapshot current,
        CancellationToken cancellationToken = default) => Unavailable<RestorePreview>();
    public Task<Result<ExecutionResult>> RestoreSnapshotAsync(RestorePreview preview, DesktopSnapshot current,
        SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default) => Unavailable<ExecutionResult>();
}
