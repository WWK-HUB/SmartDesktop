using SmartDesktop.Contracts;

namespace SmartDesktop.Mocks;

/// <summary>Mutable synthetic desktop in memory. No Win32, COM, files or real icon operations.</summary>
public sealed class MockShellAdapter(ISnapshotStore store) : IShellAdapter
{
    private DesktopSnapshot _current = DemoFixture.Snapshot();
    private readonly HashSet<Guid> _usedApprovals = [];
    public ExecutionStatus NextExecutionStatus { get; set; } = ExecutionStatus.Ok;
    public int WriteCalls { get; private set; }
    public int ScanCalls { get; private set; }
    public int ScanDelayMs { get; set; }

    public async Task<Result<DesktopSnapshot>> ScanDesktopAsync(CancellationToken cancellationToken = default)
    {
        ScanCalls++;
        if (ScanDelayMs > 0) await Task.Delay(ScanDelayMs, cancellationToken);
        return Result<DesktopSnapshot>.Success(ContractJson.Clone(_current));
    }

    public void SimulateExternalChange()
    {
        var items = _current.Items.Select((i, n) => n == 0
            ? i with { CurrentCell = new Cell(3, 1), ViewPoint = new Point(288, 106) } : i).ToArray();
        SetCurrentForTest(_current with { Items = items });
    }

    public void SetCurrentForTest(DesktopSnapshot snapshot)
    {
        var next = ContractJson.Clone(snapshot) with { SnapshotId = Guid.NewGuid(), CapturedAt = DateTimeOffset.UtcNow };
        _current = next with { Fingerprint = ContractJson.ComputeFingerprint(next) };
    }

    public Task<Result<ExecutionResult>> ExecutePlanAsync(LayoutPlan plan, DesktopSnapshot source,
        SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default) =>
        Apply(plan, source, snapshotRef, approval, ApprovalAction.Arrange, cancellationToken);

    private async Task<Result<ExecutionResult>> Apply(LayoutPlan plan, DesktopSnapshot source,
        SnapshotRef reference, Approval approval, ApprovalAction action, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var guard = PlanGuard.Validate(source, plan);
        if (!guard.Ok) return Result<ExecutionResult>.Failure(guard.Code, guard.Message);
        if (!PlanGuard.SameState(source, _current))
            return Result<ExecutionResult>.Failure(ErrorCodes.PlanStale, "模拟桌面已变化。");
        if (approval.Used || _usedApprovals.Contains(approval.ApprovalId) || approval.ApprovalId == Guid.Empty ||
            approval.PlanId != plan.PlanId || approval.SourceSnapshotId != source.SnapshotId ||
            approval.Digest != plan.Digest || approval.Action != action)
            return Result<ExecutionResult>.Failure(ErrorCodes.ApprovalInvalid, "确认不存在、不匹配或已使用。");
        var saved = await store.LoadSnapshotAsync(reference.RecordId, ct);
        if (!saved.Ok || saved.Data is null || saved.Data.Checksum != reference.Checksum ||
            saved.Data.Snapshot.SnapshotId != source.SnapshotId || reference.SourceSnapshotId != source.SnapshotId ||
            saved.Data.Snapshot.Fingerprint != source.Fingerprint ||
            saved.Data.Kind != (action == ApprovalAction.Arrange ? SnapshotKind.PreArrange : SnapshotKind.PreRestore))
            return Result<ExecutionResult>.Failure(ErrorCodes.SnapshotSaveFailed, "执行前快照引用无效。");
        // Consume approval even for partial/unknown results. No retries with the same confirmation.
        _usedApprovals.Add(approval.ApprovalId);
        var status = NextExecutionStatus;
        var moving = source.Items.Where(i => plan.TargetCells.Single(t => t.ItemId == i.ItemId).Cell != i.CurrentCell).ToArray();
        if (moving.Length > 0) WriteCalls++;
        var changed = status == ExecutionStatus.Ok ? moving.Select(i => i.ItemId).ToHashSet(StringComparer.Ordinal)
            : status == ExecutionStatus.Partial ? moving.Take(1).Select(i => i.ItemId).ToHashSet(StringComparer.Ordinal) : [];
        if (changed.Count > 0)
        {
            SetCurrentForTest(_current with { Items = _current.Items.Select(i =>
            {
                if (!changed.Contains(i.ItemId)) return i;
                var target = plan.TargetCells.Single(t => t.ItemId == i.ItemId).Cell;
                return i with { CurrentCell = target, ViewPoint = new Point(target.Col * _current.Grid.SpacingX,
                    target.Row * _current.Grid.SpacingY) };
            }).ToArray() });
        }
        var results = plan.TargetCells.Select(t =>
        {
            var actual = _current.Items.Single(i => i.ItemId == t.ItemId).CurrentCell;
            var itemStatus = status == ExecutionStatus.Unknown ? ExecutionStatus.Unknown : actual == t.Cell ? ExecutionStatus.Ok : ExecutionStatus.Failed;
            return new ItemExecutionResult(t.ItemId, t.Cell, actual, itemStatus,
                itemStatus == ExecutionStatus.Ok ? null : ErrorCodes.ShellWriteFailed);
        }).ToArray();
        return Result<ExecutionResult>.Success(new(plan.PlanId, status, results, Guid.NewGuid().ToString("N"),
            status == ExecutionStatus.Unknown ? null : _current.Fingerprint), "仅模拟执行结果。");
    }

    public Task<Result<RestorePreview>> PrepareRestoreAsync(SnapshotRecord target, DesktopSnapshot current,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ContractJson.Checksum(target with { Checksum = "" }) != target.Checksum)
            return Task.FromResult(Result<RestorePreview>.Failure(ErrorCodes.StorageCorrupt, "快照校验失败。"));
        if (ContractJson.Checksum(target.Snapshot.Grid) != ContractJson.Checksum(current.Grid))
            return Task.FromResult(Result<RestorePreview>.Failure(ErrorCodes.RestoreConflict, "显示环境或 Shell 会话变化。"));
        var matches = new List<RestoreMatch>();
        var cells = current.Items.ToDictionary(i => i.ItemId, i => i.CurrentCell, StringComparer.Ordinal);
        foreach (var old in target.Snapshot.Items)
        {
            var candidates = current.Items.Where(i => old.PersistentKey is not null && i.PersistentKey == old.PersistentKey).ToArray();
            if (old.CurrentCell is null || candidates.Length != 1 ||
                target.Snapshot.Items.Count(i => i.PersistentKey == old.PersistentKey) != 1 ||
                candidates[0].Kind != old.Kind)
                return Task.FromResult(Result<RestorePreview>.Failure(ErrorCodes.RestoreIdentityMismatch, "身份无法唯一匹配。"));
            cells[candidates[0].ItemId] = old.CurrentCell;
            matches.Add(new(old.ItemId, candidates[0].ItemId, old.PersistentKey!));
        }
        var plan = ContractJson.Seal(new LayoutPlan(Guid.NewGuid(), current.SnapshotId, current.Fingerprint,
            LayoutMode.Native, cells.Select(p => new TargetCell(p.Key, p.Value!)).ToArray(), [],
            PlanStatus.Valid, [], [], "", []));
        var valid = PlanGuard.Validate(current, plan);
        return Task.FromResult(valid.Ok ? Result<RestorePreview>.Success(new(target.RecordId, plan, matches.ToArray())) :
            Result<RestorePreview>.Failure(ErrorCodes.RestoreConflict, valid.Message));
    }

    public Task<Result<ExecutionResult>> RestoreSnapshotAsync(RestorePreview preview, DesktopSnapshot current,
        SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default) =>
        Apply(preview.Plan, current, snapshotRef, approval, ApprovalAction.Restore, cancellationToken);
}
