using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

/// <summary>B-07：写入生命周期、未知状态与解锁条件。</summary>
public sealed class WriteLifecycleTests
{
    private static WindowsShellAdapter Create(FakeDesktopProbe probe, FakeShellWriter writer,
        FakeSnapshotStore store, FakeDiagnosticLog? log = null, TimeSpan? writeTimeout = null) =>
        new(probe, writer, store, TimeSpan.FromSeconds(5), writeTimeout ?? TimeSpan.FromSeconds(2),
            TimeSpan.FromMilliseconds(50), () => DateTimeOffset.UtcNow, false, log);

    private static async Task<(WindowsShellAdapter Adapter, DesktopSnapshot Snapshot, LayoutPlan Plan,
        SnapshotRef Reference, Approval Approval)> ArrangeAsync(FakeDesktopProbe probe, FakeShellWriter writer,
        FakeSnapshotStore store, FakeDiagnosticLog? log = null)
    {
        var adapter = Create(probe, writer, store, log);
        var snapshot = (await adapter.ScanDesktopAsync()).Data!;
        var plan = ExecutionSamples.PlanMoveFirst(snapshot, ExecutionSamples.FreeCell(snapshot));
        var record = ExecutionSamples.PreArrangeRecord(snapshot);
        store.Record = record;
        var reference = new SnapshotRef(record.RecordId, snapshot.SnapshotId, record.SavedAtUtc, record.Checksum);
        return (adapter, snapshot, plan, reference, ExecutionSamples.ApprovalFor(plan));
    }

    [Fact]
    public async Task Timeout_before_the_call_is_sent_is_a_clean_failure()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter { MarkSent = false, Failure = new TimeoutException("排队超时") };
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await using var _ = adapter;

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ShellWriteFailed, result.Code);
        Assert.Equal(ShellWriteState.Idle, adapter.WriteStatus.State);
        Assert.False(adapter.WriteStatus.Sent);
    }

    [Fact]
    public async Task Timeout_after_the_call_is_sent_blocks_the_session()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter { MarkSent = true, Failure = new TimeoutException("写入超时") };
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await using var _ = adapter;

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);

        Assert.True(result.Ok);
        Assert.Equal(ExecutionStatus.Unknown, result.Data!.Status);
        Assert.Equal(ShellWriteState.Blocked, adapter.WriteStatus.State);
        Assert.True(adapter.WriteStatus.Sent);
        Assert.Contains("重新扫描", adapter.WriteStatus.Guidance, StringComparison.Ordinal);

        var second = await adapter.ExecutePlanAsync(plan, snapshot, reference, ExecutionSamples.ApprovalFor(plan));
        Assert.False(second.Ok);
        Assert.Equal(ErrorCodes.ExecutionUnknown, second.Code);
    }

    [Fact]
    public async Task Unlock_requires_confirmation_and_a_fresh_scan()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter { MarkSent = true, Failure = new TimeoutException("写入超时") };
        var store = new FakeSnapshotStore();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await using var _ = adapter;
        await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);
        Assert.Equal(ShellWriteState.Blocked, adapter.WriteStatus.State);

        var sameSnapshot = await adapter.TryUnlockAsync(snapshot, confirmedPreviousCallTerminated: true);
        Assert.False(sameSnapshot.Ok);

        // 重新扫描产生新版本，但没人工确认 -> 不能解锁。
        probe.Result = Samples.Probe(null,
            Samples.Item(@"C:\d\a.lnk", 192, 0),
            Samples.Item(@"C:\d\b.lnk", 96, 106));
        var fresh = (await adapter.ScanDesktopAsync()).Data!;
        Assert.NotEqual(snapshot.SnapshotId, fresh.SnapshotId);
        var noConfirmation = await adapter.TryUnlockAsync(fresh, confirmedPreviousCallTerminated: false);
        Assert.False(noConfirmation.Ok);

        var unlocked = await adapter.TryUnlockAsync(fresh, confirmedPreviousCallTerminated: true);
        Assert.True(unlocked.Ok, unlocked.Message);
        Assert.Equal(ShellWriteState.Idle, adapter.WriteStatus.State);

        // 解锁后必须用新快照重新出计划、重新确认，才能写入。
        writer.Failure = null;
        writer.Handler = (layout, source) => ExecutionSamples.OkOutcome(layout);
        var newPlan = ExecutionSamples.PlanMoveFirst(fresh, ExecutionSamples.FreeCell(fresh));
        var newRecord = ExecutionSamples.PreArrangeRecord(fresh);
        store.Record = newRecord;
        var executed = await adapter.ExecutePlanAsync(newPlan, fresh,
            new SnapshotRef(newRecord.RecordId, fresh.SnapshotId, newRecord.SavedAtUtc, newRecord.Checksum),
            ExecutionSamples.ApprovalFor(newPlan));
        Assert.True(executed.Ok, executed.Message);
        Assert.Equal(ExecutionStatus.Ok, executed.Data!.Status);
    }

    [Fact]
    public async Task Restart_does_not_silently_reuse_the_old_approval()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter { MarkSent = true, Failure = new TimeoutException("写入超时") };
        var store = new FakeSnapshotStore();
        var (first, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store);
        await first.ExecutePlanAsync(plan, snapshot, reference, approval);
        await first.DisposeAsync();

        // 模拟「重启程序」：新的适配器实例，用旧快照/旧确认再执行。
        var second = Create(probe, new FakeShellWriter(), store);
        await using var _ = second;
        var result = await second.ExecutePlanAsync(plan, snapshot, reference, approval);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.PlanStale, result.Code);
        Assert.NotEqual(ShellWriteState.Blocked, second.WriteStatus.State);
    }

    [Fact]
    public async Task Diagnostics_record_the_write_lifecycle()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter { MarkSent = true, Failure = new TimeoutException("写入超时") };
        var store = new FakeSnapshotStore();
        var log = new FakeDiagnosticLog();
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store, log);
        await using var _ = adapter;

        await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);

        Assert.Contains(log.Events, entry => entry.Code == "WRITE_QUEUED");
        Assert.Contains(log.Events, entry => entry.Code == "WRITE_UNKNOWN_BLOCKED");

        probe.Result = Samples.Probe(null, Samples.Item(@"C:\d\a.lnk", 192, 0));
        var fresh = (await adapter.ScanDesktopAsync()).Data!;
        await adapter.TryUnlockAsync(fresh, confirmedPreviousCallTerminated: true);

        Assert.Contains(log.Events, entry => entry.Code == "WRITE_UNLOCKED");
    }

    [Fact]
    public async Task Reentrant_write_is_rejected_as_busy()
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
        var second = await adapter.ExecutePlanAsync(plan, snapshot, reference, ExecutionSamples.ApprovalFor(plan));
        gate.Set();
        var firstResult = await first;

        Assert.True(firstResult.Ok, firstResult.Message);
        Assert.False(second.Ok);
        Assert.Equal(ErrorCodes.Busy, second.Code);
    }
}
