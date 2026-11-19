using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

internal sealed class FakeSnapshotStore : ISnapshotStore
{
    internal SnapshotRecord? Record { get; set; }
    internal SnapshotRecord? HistoricalRecord { get; set; }

    internal bool FailLoad { get; set; }

    internal int LoadCalls { get; private set; }

    public Task<Result<SnapshotRef>> SaveSnapshotAsync(DesktopSnapshot snapshot, SnapshotKind kind,
        CancellationToken cancellationToken = default)
    {
        var record = new SnapshotRecord(Guid.NewGuid(), ContractVersion.Schema, snapshot, DateTimeOffset.UtcNow, kind,
            string.Empty);
        record = record with { Checksum = ContractJson.Checksum(record) };
        Record = record;
        return Task.FromResult(Result<SnapshotRef>.Success(
            new SnapshotRef(record.RecordId, snapshot.SnapshotId, record.SavedAtUtc, record.Checksum)));
    }

    public Task<Result<SnapshotSummary[]>> ListSnapshotsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<SnapshotSummary[]>.Success([]));

    public Task<Result<SnapshotRecord>> LoadSnapshotAsync(Guid recordId, CancellationToken cancellationToken = default)
    {
        LoadCalls++;
        var record = Record?.RecordId == recordId ? Record : HistoricalRecord;
        if (FailLoad || record?.RecordId != recordId)
        {
            return Task.FromResult(Result<SnapshotRecord>.Failure(ErrorCodes.StorageCorrupt, "快照不可读取。"));
        }

        return Task.FromResult(Result<SnapshotRecord>.Success(record));
    }
}

internal sealed class FakeShellWriter : IShellWriter
{
    internal ShellWriteOutcome? Outcome { get; set; }

    internal Exception? Failure { get; set; }

    internal Func<LayoutPlan, DesktopSnapshot, ShellWriteOutcome>? Handler { get; set; }

    internal Action? BeforeSend { get; set; }

    internal int Calls { get; private set; }

    internal int WritesSent { get; private set; }

    /// <summary>模拟「COM 调用已发出」；设为 false 可测试写前失败。</summary>
    internal bool MarkSent { get; set; } = true;

    public ShellWriteOutcome Write(LayoutPlan plan, DesktopSnapshot source, WriteAttempt attempt)
    {
        Calls++;
        BeforeSend?.Invoke();
        if (MarkSent && Outcome?.Sent != false)
        {
            attempt.MarkSent();
            WritesSent++;
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        if (Handler is not null)
        {
            return Handler(plan, source);
        }

        return Outcome ?? new ShellWriteOutcome(false, ExecutionStatus.Failed, [],
            ErrorCodes.ShellWriteFailed, "测试未配置结果。");
    }
}

internal sealed class FakeDiagnosticLog : IDiagnosticLog
{
    internal List<DiagnosticEvent> Events { get; } = [];

    public Task<Result<Unit>> WriteAsync(DiagnosticEvent entry, CancellationToken cancellationToken = default)
    {
        var validation = PreferenceGuard.Validate(entry);
        if (!validation.Ok) return Task.FromResult(validation);
        Events.Add(entry);
        return Task.FromResult(Result<Unit>.Success(new Unit()));
    }

    public Task<Result<DiagnosticEvent[]>> ReadTraceAsync(string traceId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<DiagnosticEvent[]>.Success(
            Events.Where(entry => entry.TraceId == traceId).ToArray()));
}

internal static class ExecutionSamples
{
    /// <summary>把第 0 个图标移到空格，其余不动；返回 sealed 计划。</summary>
    internal static LayoutPlan PlanMoveFirst(DesktopSnapshot snapshot, Cell target)
    {
        var targets = snapshot.Items
            .Select((item, index) => new TargetCell(item.ItemId, index == 0 ? target : item.CurrentCell!))
            .ToArray();
        return ContractJson.Seal(new LayoutPlan(Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint,
            LayoutMode.Native, targets, [], PlanStatus.Valid, [], [], string.Empty, []));
    }

    internal static Cell FreeCell(DesktopSnapshot snapshot)
    {
        var used = snapshot.Items.Where(item => item.CurrentCell is not null).Select(item => item.CurrentCell!).ToHashSet();
        for (var row = 0; row < snapshot.Grid.Rows; row++)
        {
            for (var col = 0; col < snapshot.Grid.Columns; col++)
            {
                var cell = new Cell(col, row);
                if (!used.Contains(cell))
                {
                    return cell;
                }
            }
        }

        throw new InvalidOperationException("示例桌面没有空格。");
    }

    internal static Approval ApprovalFor(LayoutPlan plan) =>
        new(Guid.NewGuid(), ApprovalAction.Arrange, plan.PlanId, plan.SourceSnapshotId, plan.Digest,
            DateTimeOffset.UtcNow, false);

    internal static SnapshotRecord PreArrangeRecord(DesktopSnapshot snapshot)
    {
        var record = new SnapshotRecord(Guid.NewGuid(), ContractVersion.Schema, snapshot, DateTimeOffset.UtcNow,
            SnapshotKind.PreArrange, string.Empty);
        return record with { Checksum = ContractJson.Checksum(record) };
    }

    internal static ShellWriteOutcome OkOutcome(LayoutPlan plan, ExecutionStatus status = ExecutionStatus.Ok)
    {
        var items = plan.TargetCells
            .Select(target => new ShellWriteItemResult(target.ItemId, target.Cell, target.Cell, status, null))
            .ToArray();
        return new ShellWriteOutcome(true, status, items, null, null);
    }
}
