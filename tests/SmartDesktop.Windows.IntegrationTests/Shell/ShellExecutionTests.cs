using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

public sealed class ShellExecutionTests
{
    private static WindowsShellAdapter Create(FakeDesktopProbe probe, FakeShellWriter writer,
        FakeSnapshotStore? store = null, TimeSpan? writeTimeout = null) =>
        new(probe, writer, store, TimeSpan.FromSeconds(5), writeTimeout ?? TimeSpan.FromSeconds(2),
            TimeSpan.FromMilliseconds(50), () => DateTimeOffset.UtcNow, false);

    private static async Task<(WindowsShellAdapter Adapter, DesktopSnapshot Snapshot, LayoutPlan Plan,
        SnapshotRef Reference, Approval Approval)> ArrangeAsync(FakeDesktopProbe probe, FakeShellWriter writer,
        FakeSnapshotStore? store = null)
    {
        var adapter = Create(probe, writer, store);
        var scan = await adapter.ScanDesktopAsync();
        Assert.True(scan.Ok, scan.Message);
        var snapshot = scan.Data!;
        var plan = ExecutionSamples.PlanMoveFirst(snapshot, ExecutionSamples.FreeCell(snapshot));
        var record = ExecutionSamples.PreArrangeRecord(snapshot);
        store ??= new FakeSnapshotStore();
        store.Record = record;
        var reference = new SnapshotRef(record.RecordId, snapshot.SnapshotId, record.SavedAtUtc, record.Checksum);
        var approval = ExecutionSamples.ApprovalFor(plan);
        return (adapter, snapshot, plan, reference, approval);
    }

    [Fact]
    public async Task Executes_one_icon_and_reports_readback()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter();
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await using var _ = adapter;

        var target = plan.TargetCells.First().Cell;
        writer.Handler = (layout, source) =>
        {
            MoveFirstItemInProbe(probe, target, source.Grid);
            return ExecutionSamples.OkOutcome(layout);
        };

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(ExecutionStatus.Ok, result.Data!.Status);
        Assert.Equal(1, writer.Calls);
        Assert.All(result.Data.ItemResults, item => Assert.Equal(ExecutionStatus.Ok, item.Status));
        Assert.NotNull(result.Data.ActualFingerprint);
    }

    [Fact]
    public async Task Rejects_a_forged_digest_without_writing()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter { Outcome = null };
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await using var _ = adapter;
        var forged = approval with { Digest = "forged" };

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, forged);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ApprovalInvalid, result.Code);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task Rejects_an_already_used_approval_without_writing()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter();
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await using var _ = adapter;

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval with { Used = true });

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ApprovalInvalid, result.Code);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task Rejects_when_the_persisted_snapshot_does_not_match()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter();
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, _) = await ArrangeAsync(probe, writer, store);
        await using var __ = adapter;
        var approval = ExecutionSamples.ApprovalFor(plan);
        store.Record = store.Record! with { Checksum = "tampered" };

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, result.Code);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task Rejects_when_no_snapshot_store_is_configured()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter();
        var adapter = Create(probe, writer, store: null);
        await using var _ = adapter;
        var scan = await adapter.ScanDesktopAsync();
        var snapshot = scan.Data!;
        var plan = ExecutionSamples.PlanMoveFirst(snapshot, ExecutionSamples.FreeCell(snapshot));
        var record = ExecutionSamples.PreArrangeRecord(snapshot);
        var reference = new SnapshotRef(record.RecordId, snapshot.SnapshotId, record.SavedAtUtc, record.Checksum);

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, ExecutionSamples.ApprovalFor(plan));

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, result.Code);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task Rejects_when_the_desktop_changed_after_the_scan()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter();
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await using var _ = adapter;
        probe.Result = Samples.Probe(null, Samples.Item(@"C:\d\a.lnk", 96, 0));

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.PlanStale, result.Code);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task Treats_a_timeout_as_unknown_and_blocks_further_writes()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter { Failure = new TimeoutException("模拟写入超时") };
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await using var _ = adapter;

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);

        Assert.True(result.Ok); // 调用成功返回「结果未知」报告
        Assert.Equal(ExecutionStatus.Unknown, result.Data!.Status);
        Assert.All(result.Data.ItemResults, item => Assert.Equal(ExecutionStatus.Unknown, item.Status));
        Assert.Equal(1, writer.Calls);

        var second = await adapter.ExecutePlanAsync(plan, snapshot, reference,
            ExecutionSamples.ApprovalFor(plan));
        Assert.False(second.Ok);
        Assert.Equal(ErrorCodes.ExecutionUnknown, second.Code);
        Assert.Equal(1, writer.Calls);
    }

    [Fact]
    public async Task Reports_failure_when_no_write_was_sent()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter
        {
            Outcome = new ShellWriteOutcome(false, ExecutionStatus.Failed, [], ErrorCodes.ShellWriteFailed,
                "目标图标不在桌面上。")
        };
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await using var _ = adapter;

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ShellWriteFailed, result.Code);
        Assert.Equal(1, writer.Calls);
    }

    [Fact]
    public async Task Returns_partial_when_only_some_items_moved()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter();
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await using var _ = adapter;
        writer.Outcome = ExecutionSamples.OkOutcome(plan, ExecutionStatus.Partial);

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);

        Assert.True(result.Ok);
        Assert.Equal(ExecutionStatus.Partial, result.Data!.Status);
    }

    [Fact]
    public async Task Rejects_a_second_concurrent_execution_as_busy()
    {
        var probe = new FakeDesktopProbe();
        var gate = new ManualResetEventSlim(false);
        var writer = new FakeShellWriter
        {
            Handler = (layout, source) =>
            {
                gate.Wait(TimeSpan.FromSeconds(5));
                return ExecutionSamples.OkOutcome(layout);
            }
        };
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await using var _ = adapter;

        var first = adapter.ExecutePlanAsync(plan, snapshot, reference, approval);
        await Task.Delay(150);
        var second = await adapter.ExecutePlanAsync(plan, snapshot, reference,
            ExecutionSamples.ApprovalFor(plan));
        gate.Set();
        var firstResult = await first;

        Assert.True(firstResult.Ok, firstResult.Message);
        Assert.False(second.Ok);
        Assert.Equal(ErrorCodes.Busy, second.Code);
    }

    [Fact]
    public async Task Rejects_executing_the_same_plan_twice()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter();
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await using var _ = adapter;
        writer.Outcome = ExecutionSamples.OkOutcome(plan);

        var first = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);
        var second = await adapter.ExecutePlanAsync(plan, snapshot, reference,
            ExecutionSamples.ApprovalFor(plan));

        Assert.True(first.Ok, first.Message);
        Assert.False(second.Ok);
        Assert.Equal(ErrorCodes.PlanBlocked, second.Code);
        Assert.Equal(1, writer.Calls);
    }

    private static void MoveFirstItemInProbe(FakeDesktopProbe probe, Cell target, DesktopGrid grid)
    {
        var environment = probe.Result.Environment;
        var items = probe.Result.Items.ToArray();
        var originX = grid.Origin?.X ?? 0;
        var originY = grid.Origin?.Y ?? 0;
        items[0] = items[0] with
        {
            PixelX = originX + target.Col * grid.SpacingX,
            PixelY = originY + target.Row * grid.SpacingY
        };
        probe.Result = new ProbeResult(environment, items, probe.Result.Notes);
    }
}
