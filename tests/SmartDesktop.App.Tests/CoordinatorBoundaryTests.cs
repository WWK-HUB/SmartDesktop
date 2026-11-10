using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.App.Tests;

public sealed class CoordinatorBoundaryTests
{
    private sealed class ThrowingHistoryStore(MockStore inner) : ISnapshotStore
    {
        public Task<Result<SnapshotRef>> SaveSnapshotAsync(DesktopSnapshot snapshot, SnapshotKind kind, CancellationToken cancellationToken = default) => inner.SaveSnapshotAsync(snapshot, kind, cancellationToken);
        public Task<Result<SnapshotRecord>> LoadSnapshotAsync(Guid recordId, CancellationToken cancellationToken = default) => inner.LoadSnapshotAsync(recordId, cancellationToken);
        public Task<Result<SnapshotSummary[]>> ListSnapshotsAsync(CancellationToken cancellationToken = default) => throw new InvalidOperationException("synthetic history failure");
    }

    [Fact]
    public async Task History_read_exception_after_execution_does_not_hide_successful_item_report()
    {
        var store = new MockStore();
        var history = new ThrowingHistoryStore(store);
        var shell = new MockShellAdapter(store);
        var app = new AppCoordinator(shell, new MockPlanner(), history, new MockZones());
        var view = new DesktopWorkspace(app, history, store, [DemoFixture.Template()]);
        await view.ScanAsync();
        await view.PreviewAsync();
        await view.ConfirmAsync(true);
        Assert.Equal(WorkspacePage.Result, view.Page);
        Assert.StartsWith("ok", view.ExecutionSummary);
        Assert.Equal(8, view.ExecutionItems.Length);
        Assert.Contains("历史读取异常", view.Message);
        Assert.Equal(1, shell.WriteCalls);
    }

    private sealed class AlteredStore(MockStore inner, string mutation) : ISnapshotStore
    {
        public Task<Result<SnapshotRef>> SaveSnapshotAsync(DesktopSnapshot snapshot, SnapshotKind kind, CancellationToken cancellationToken = default) => inner.SaveSnapshotAsync(snapshot, kind, cancellationToken);
        public Task<Result<SnapshotSummary[]>> ListSnapshotsAsync(CancellationToken cancellationToken = default) => inner.ListSnapshotsAsync(cancellationToken);
        public async Task<Result<SnapshotRecord>> LoadSnapshotAsync(Guid recordId, CancellationToken cancellationToken = default)
        {
            var record = (await inner.LoadSnapshotAsync(recordId, cancellationToken)).Data!;
            return Result<SnapshotRecord>.Success(mutation switch
            {
                "id" => record with { RecordId = Guid.NewGuid() },
                "kind" => record with { Kind = SnapshotKind.Manual },
                "version" => record with { SchemaVersion = 999 },
                "time" => record with { SavedAtUtc = record.SavedAtUtc.AddSeconds(1) },
                _ => record with { Snapshot = record.Snapshot with { Warnings = ["tampered metadata"] } }
            });
        }
    }

    private sealed class FaultShell(MockShellAdapter inner) : IShellAdapter
    {
        public bool FailScan { get; set; }
        public bool ThrowWrite { get; set; }
        public bool ThrowPostWriteScan { get; set; }
        public Task<Result<DesktopSnapshot>> ScanDesktopAsync(CancellationToken cancellationToken = default)
        {
            if (ThrowPostWriteScan && inner.WriteCalls > 0) throw new InvalidOperationException("synthetic readback exception");
            return FailScan ? Task.FromResult(Result<DesktopSnapshot>.Failure(ErrorCodes.ScanUnavailable, "synthetic scan failure")) : inner.ScanDesktopAsync(cancellationToken);
        }
        public Task<Result<ExecutionResult>> ExecutePlanAsync(LayoutPlan plan, DesktopSnapshot source, SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default) =>
            ThrowWrite ? throw new OperationCanceledException("synthetic dispatched write exception") : inner.ExecutePlanAsync(plan, source, snapshotRef, approval, cancellationToken);
        public Task<Result<RestorePreview>> PrepareRestoreAsync(SnapshotRecord target, DesktopSnapshot current, CancellationToken cancellationToken = default) => inner.PrepareRestoreAsync(target, current, cancellationToken);
        public Task<Result<ExecutionResult>> RestoreSnapshotAsync(RestorePreview preview, DesktopSnapshot current, SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default) => inner.RestoreSnapshotAsync(preview, current, snapshotRef, approval, cancellationToken);
    }

    [Theory]
    [InlineData("id")] [InlineData("kind")] [InlineData("version")] [InlineData("time")] [InlineData("checksum")]
    public async Task Backup_readback_must_verify_provenance_and_recomputed_checksum(string mutation)
    {
        var store = new MockStore();
        var shell = new MockShellAdapter(store);
        var app = new AppCoordinator(shell, new MockPlanner(), new AlteredStore(store, mutation), new MockZones());
        await app.ScanAsync();
        await app.PreviewAsync(DemoFixture.Template());
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, (await app.ConfirmAsync(true)).Code);
        Assert.Equal(0, shell.WriteCalls);
        Assert.Null(app.Plan);
    }
    [Fact]
    public async Task Failed_rescan_discards_stale_source_and_classification()
    {
        var store = new MockStore();
        var shell = new FaultShell(new MockShellAdapter(store));
        var app = new AppCoordinator(shell, new MockPlanner(), store, new MockZones());
        await app.ScanAsync();
        await app.ClassifyAsync();
        shell.FailScan = true;
        Assert.False((await app.ScanAsync()).Ok);
        Assert.Null(app.Source);
        Assert.Empty(app.Assignments);
        Assert.Equal(AppState.Idle, app.State);
        Assert.False((await app.PreviewAsync(DemoFixture.Template())).Ok);
    }
    [Fact]
    public async Task Exception_after_write_dispatch_is_unknown_even_when_exception_is_cancellation()
    {
        var store = new MockStore();
        var shell = new FaultShell(new MockShellAdapter(store)) { ThrowWrite = true };
        var app = new AppCoordinator(shell, new MockPlanner(), store, new MockZones());
        await app.ScanAsync();
        await app.PreviewAsync(DemoFixture.Template());
        Assert.Equal(ErrorCodes.ExecutionUnknown, (await app.ConfirmAsync(true)).Code);
        Assert.True(app.HasUnknownWrite);
        Assert.Equal(AppState.Result, app.State);
        Assert.Equal(ErrorCodes.ExecutionUnknown, (await app.ScanAsync()).Code);
        Assert.True((await app.HideZonesAsync()).Ok);
    }
    [Fact]
    public async Task Exception_in_visual_verification_preserves_completed_coordinate_result()
    {
        var store = new MockStore();
        var mock = new MockShellAdapter(store);
        var shell = new FaultShell(mock) { ThrowPostWriteScan = true };
        var zones = new MockZones();
        var app = new AppCoordinator(shell, new MockPlanner(), store, zones);
        await app.ScanAsync();
        await app.PreviewAsync(DemoFixture.Template(LayoutMode.Zones));
        Assert.Equal(ExecutionStatus.Ok, (await app.ConfirmAsync(true)).Data!.Status);
        Assert.Equal(VisualState.F, app.VisualState);
        Assert.Equal(VisualState.N, zones.State);
        Assert.False(app.HasUnknownWrite);
        Assert.Equal(1, mock.WriteCalls);
    }
}
