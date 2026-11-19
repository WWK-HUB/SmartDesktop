using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

/// <summary>B-07：写入生命周期、未知状态与解锁条件。</summary>
public sealed class WriteLifecycleTests
{
    private static WindowsShellAdapter Create(FakeDesktopProbe probe, FakeShellWriter writer,
        FakeSnapshotStore store, FakeDiagnosticLog? log = null, TimeSpan? writeTimeout = null,
        WriteInterlock? interlock = null) =>
        new(probe, writer, store, TimeSpan.FromSeconds(5), writeTimeout ?? TimeSpan.FromSeconds(2),
            TimeSpan.FromMilliseconds(50), () => DateTimeOffset.UtcNow, false, log, interlock);

    private static async Task<(WindowsShellAdapter Adapter, DesktopSnapshot Snapshot, LayoutPlan Plan,
        SnapshotRef Reference, Approval Approval)> ArrangeAsync(FakeDesktopProbe probe, FakeShellWriter writer,
        FakeSnapshotStore store, FakeDiagnosticLog? log = null, WriteInterlock? interlock = null,
        TimeSpan? writeTimeout = null)
    {
        var adapter = Create(probe, writer, store, log, writeTimeout, interlock);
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
    public async Task Cancellation_during_preparation_cannot_send_a_late_write()
    {
        using var release = new ManualResetEventSlim(false);
        using var cancellation = new CancellationTokenSource();
        var preparing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter
        {
            BeforeSend = () =>
            {
                preparing.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(20))) throw new TimeoutException();
            },
            Handler = (layout, _) => ExecutionSamples.OkOutcome(layout)
        };
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer,
            new FakeSnapshotStore(), writeTimeout: TimeSpan.FromSeconds(15));
        await using var _ = adapter;

        var running = adapter.ExecutePlanAsync(plan, snapshot, reference, approval, cancellation.Token);
        try
        {
            await preparing.Task.WaitAsync(TimeSpan.FromSeconds(10));
            cancellation.Cancel();
            Assert.Equal(ErrorCodes.Cancelled, (await running.WaitAsync(TimeSpan.FromSeconds(5))).Code);
        }
        finally
        {
            release.Set();
        }

        Assert.True((await adapter.ScanDesktopAsync()).Ok); // The STA has drained the earlier callback.
        Assert.Equal(0, writer.WritesSent);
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
    public async Task Timed_out_write_remains_in_flight_until_the_sta_returns()
    {
        using var release = new ManualResetEventSlim(false);
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter
        {
            Handler = (layout, _) =>
            {
                sent.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(20))) throw new TimeoutException();
                return ExecutionSamples.OkOutcome(layout);
            }
        };
        var (adapter, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer,
            new FakeSnapshotStore(), writeTimeout: TimeSpan.FromSeconds(2));
        await using var _ = adapter;

        var running = adapter.ExecutePlanAsync(plan, snapshot, reference, approval);
        try
        {
            await sent.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var report = await running.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(ExecutionStatus.Unknown, report.Data!.Status);
            Assert.All(report.Data.ItemResults, item => Assert.Null(item.ActualCell));
            Assert.Equal(ErrorCodes.Busy, (await adapter.TryUnlockAsync(snapshot, true)).Code);
        }
        finally
        {
            release.Set();
        }

        var fresh = (await adapter.ScanDesktopAsync()).Data!;
        Assert.True((await adapter.TryUnlockAsync(fresh, true)).Ok);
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

        // Even with identical coordinates, an unknown result invalidates the old snapshot.
        var fresh = (await adapter.ScanDesktopAsync()).Data!;
        Assert.NotEqual(snapshot.SnapshotId, fresh.SnapshotId);
        var noConfirmation = await adapter.TryUnlockAsync(fresh, confirmedPreviousCallTerminated: false);
        Assert.False(noConfirmation.Ok);

        var unlocked = await adapter.TryUnlockAsync(fresh, confirmedPreviousCallTerminated: true);
        Assert.True(unlocked.Ok, unlocked.Message);
        Assert.Equal(ShellWriteState.Idle, adapter.WriteStatus.State);

        // 解锁后必须用新快照重新出计划、重新确认，才能写入。
        var preUnlock = ExecutionSamples.PlanMoveFirst(fresh, ExecutionSamples.FreeCell(fresh));
        var rejected = await adapter.ExecutePlanAsync(preUnlock, fresh, reference, ExecutionSamples.ApprovalFor(preUnlock));
        Assert.Equal(ErrorCodes.PlanStale, rejected.Code);
        fresh = (await adapter.ScanDesktopAsync()).Data!;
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
    public async Task Restart_preserves_unknown_lock_even_with_a_new_plan_and_approval()
    {
        var directory = Directory.CreateTempSubdirectory("SmartDesktop-B07-");
        var markerPath = Path.Combine(directory.FullName, "pending");
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter { MarkSent = true, Failure = new TimeoutException("写入超时") };
        var store = new FakeSnapshotStore();
        try
        {
            var (first, snapshot, plan, reference, approval) = await ArrangeAsync(probe, writer, store,
                interlock: new WriteInterlock(markerPath));
            string traceId;
            await using (first)
            {
                var result = await first.ExecutePlanAsync(plan, snapshot, reference, approval);
                Assert.Equal(ExecutionStatus.Unknown, result.Data!.Status);
                traceId = result.TraceId;
            }

            var secondWriter = new FakeShellWriter();
            var (second, fresh, newPlan, newReference, newApproval) = await ArrangeAsync(probe, secondWriter, store,
                interlock: new WriteInterlock(markerPath));
            await using (second)
            {
                var rejected = await second.ExecutePlanAsync(newPlan, fresh, newReference, newApproval);
                Assert.Equal(ErrorCodes.ExecutionUnknown, rejected.Code);
                Assert.Equal(traceId, rejected.TraceId);
                Assert.Equal(0, secondWriter.WritesSent);
                Assert.True((await second.TryUnlockAsync(fresh, true)).Ok);
                Assert.Null(new WriteInterlock(markerPath).ReadPending());

                var afterUnlock = (await second.ScanDesktopAsync()).Data!;
                var confirmedPlan = ExecutionSamples.PlanMoveFirst(afterUnlock, ExecutionSamples.FreeCell(afterUnlock));
                var record = ExecutionSamples.PreArrangeRecord(afterUnlock);
                store.Record = record;
                secondWriter.Handler = (layout, _) => ExecutionSamples.OkOutcome(layout);
                var completed = await second.ExecutePlanAsync(confirmedPlan, afterUnlock,
                    new SnapshotRef(record.RecordId, afterUnlock.SnapshotId, record.SavedAtUtc, record.Checksum),
                    ExecutionSamples.ApprovalFor(confirmedPlan));

                Assert.Equal(ExecutionStatus.Ok, completed.Data!.Status);
                Assert.Null(new WriteInterlock(markerPath).ReadPending());
            }
        }
        finally
        {
            File.Delete(markerPath);
            directory.Delete();
        }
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

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);
        var fresh = (await adapter.ScanDesktopAsync()).Data!;
        var unlocked = await adapter.TryUnlockAsync(fresh, confirmedPreviousCallTerminated: true);

        Assert.True(unlocked.Ok);
        Assert.Equal(result.TraceId, result.Data!.TraceId);
        Assert.Equal(result.TraceId, unlocked.TraceId);
        var trace = await log.ReadTraceAsync(result.TraceId);
        Assert.Equal(new[] { ("lifecycle", ErrorCodes.Busy), ("execute", ErrorCodes.ExecutionUnknown),
            ("lifecycle", ErrorCodes.Ok) }, trace.Data!.Select(entry => (entry.Operation, entry.Code)));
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
