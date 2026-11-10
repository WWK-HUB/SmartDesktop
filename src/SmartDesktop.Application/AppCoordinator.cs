using SmartDesktop.Contracts;

namespace SmartDesktop.Application;

/// <summary>Minimal shared orchestration seam for A. UI creates approval only from an explicit confirmation.</summary>
public sealed class AppCoordinator(IShellAdapter shell, IPlanner planner, ISnapshotStore store, IZonesOverlay zones)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _unknownWrite;
    private RestorePreview? _restore;
    public AppState State { get; private set; } = AppState.Idle;
    public VisualState VisualState { get; private set; } = VisualState.N;
    public string? VisualError { get; private set; }
    public DesktopSnapshot? Source { get; private set; }
    public LayoutPlan? Plan { get; private set; }
    public LayoutPlan? LastAttemptedPlan { get; private set; }
    public CategoryAssignment[] Assignments { get; private set; } = [];
    public ExecutionResult? LastExecution { get; private set; }
    public bool HasUnknownWrite => _unknownWrite;

    public Task<Result<DesktopSnapshot>> ScanAsync(CancellationToken ct = default) => Serialized(async () =>
    {
        InvalidatePreview();
        Source = null;
        Assignments = [];
        State = AppState.Idle;
        var result = await shell.ScanDesktopAsync(ct);
        if (result.Ok && result.Data is not null)
        {
            Source = result.Data;
            State = AppState.Scanned;
        }
        return result;
    });

    public Task<Result<CategoryAssignment[]>> ClassifyAsync(CancellationToken ct = default) => Serialized(async () =>
    {
        InvalidatePreview();
        Assignments = [];
        if (Source is null) return Result<CategoryAssignment[]>.Failure(ErrorCodes.ScanUnavailable, "请先扫描。");
        State = AppState.Editing;
        var result = await planner.ClassifyAsync(Source, [], new ClassificationOptions(false, []), ct);
        if (result.Ok && result.Data is not null) Assignments = ContractJson.Clone(result.Data);
        return result;
    });

    public Task<Result<LayoutPlan>> PreviewAsync(LayoutTemplate template, CancellationToken ct = default) => Serialized(async () =>
    {
        InvalidatePreview();
        if (Source is null) return Result<LayoutPlan>.Failure(ErrorCodes.ScanUnavailable, "请先扫描。");
        State = AppState.Editing;
        var assigned = await planner.ClassifyAsync(Source, [], new ClassificationOptions(false, []), ct);
        if (!assigned.Ok || assigned.Data is null) return Result<LayoutPlan>.Failure(assigned.Code, assigned.Message);
        Assignments = ContractJson.Clone(assigned.Data);
        var result = await planner.CreatePlanAsync(Source, assigned.Data, template, ct);
        if (!result.Ok || result.Data is null) return result;
        LastAttemptedPlan = ContractJson.Clone(result.Data);
        var guard = PlanGuard.Validate(Source, result.Data);
        if (!guard.Ok) return Result<LayoutPlan>.Failure(guard.Code, guard.Message);
        Plan = result.Data;
        State = AppState.Preview;
        return result;
    });

    public Task<Result<RestorePreview>> PreviewRestoreAsync(Guid recordId, CancellationToken ct = default) => Serialized(async () =>
    {
        InvalidatePreview();
        var record = await store.LoadSnapshotAsync(recordId, ct);
        if (!record.Ok || record.Data is null) return Result<RestorePreview>.Failure(record.Code, record.Message);
        var scan = await shell.ScanDesktopAsync(ct);
        if (!scan.Ok || scan.Data is null) return Result<RestorePreview>.Failure(scan.Code, scan.Message);
        Source = scan.Data;
        Assignments = [];
        var prepared = await shell.PrepareRestoreAsync(record.Data, Source, ct);
        if (prepared.Ok && prepared.Data is not null)
        {
            var guard = PlanGuard.Validate(Source, prepared.Data.Plan);
            if (!guard.Ok) return Result<RestorePreview>.Failure(guard.Code, guard.Message);
            _restore = ContractJson.Clone(prepared.Data);
            Plan = ContractJson.Clone(prepared.Data.Plan);
            LastAttemptedPlan = Plan;
            State = AppState.Restoring;
        }
        return prepared;
    });

    public Task<Result<ExecutionResult>> ConfirmAsync(bool explicitlyConfirmed, CancellationToken ct = default) => Serialized(async () =>
    {
        if (!explicitlyConfirmed || Source is null || Plan is null || State is not (AppState.Preview or AppState.Restoring))
            return Result<ExecutionResult>.Failure(ErrorCodes.ApprovalInvalid, "需要有效预览和明确确认。");
        var source = ContractJson.Clone(Source);
        var plan = ContractJson.Clone(Plan);
        var restore = _restore is null ? null : ContractJson.Clone(_restore);
        var guard = PlanGuard.Validate(source, plan);
        if (!guard.Ok) { InvalidatePreview(); return Result<ExecutionResult>.Failure(guard.Code, guard.Message); }
        State = AppState.Committing;
        LastExecution = null;
        try
        {
            var fresh = await shell.ScanDesktopAsync(ct);
            if (!fresh.Ok || fresh.Data is null) return Result<ExecutionResult>.Failure(fresh.Code, fresh.Message);
            if (!PlanGuard.SameState(source, fresh.Data))
                return Result<ExecutionResult>.Failure(ErrorCodes.PlanStale, "预览后桌面已改变，请重新扫描和确认。");
            var backup = await store.SaveSnapshotAsync(fresh.Data, restore is null ? SnapshotKind.PreArrange : SnapshotKind.PreRestore, ct);
            if (!backup.Ok || backup.Data is null)
                return Result<ExecutionResult>.Failure(ErrorCodes.SnapshotSaveFailed, backup.Message);
            // Verify returned reference as well as saved content; production D must verify file and index.
            var saved = await store.LoadSnapshotAsync(backup.Data.RecordId, ct);
            if (!saved.Ok || saved.Data is null || backup.Data.SourceSnapshotId != source.SnapshotId ||
                saved.Data.RecordId != backup.Data.RecordId || saved.Data.SavedAtUtc != backup.Data.SavedAtUtc ||
                saved.Data.SchemaVersion != ContractVersion.Schema ||
                saved.Data.Kind != (restore is null ? SnapshotKind.PreArrange : SnapshotKind.PreRestore) ||
                saved.Data.Checksum != backup.Data.Checksum ||
                saved.Data.Checksum != ContractJson.Checksum(saved.Data with { Checksum = "" }) ||
                !PlanGuard.SameState(source, saved.Data.Snapshot))
                return Result<ExecutionResult>.Failure(ErrorCodes.SnapshotSaveFailed, "快照复读或关联核验失败。");
            ct.ThrowIfCancellationRequested(); // Cancellation is honored before crossing write boundary.
            var approval = new Approval(Guid.NewGuid(), restore is null ? ApprovalAction.Arrange : ApprovalAction.Restore,
                plan.PlanId, source.SnapshotId, plan.Digest, DateTimeOffset.UtcNow, false);
            var hidden = await zones.HideZonesAsync(ct);
            if (!hidden.Ok)
            {
                VisualState = VisualState.F;
                VisualError = hidden.Code;
                return Result<ExecutionResult>.Failure(ErrorCodes.ZonesUnavailable, "无法隐藏旧分区，未发起写入。");
            }
            VisualState = VisualState.N;
            VisualError = null;
            // Hide can be asynchronous. Re-check cancellation at the actual dispatch boundary.
            ct.ThrowIfCancellationRequested();
            Result<ExecutionResult> execution;
            try
            {
                // Once dispatched, cancellation is not proof that a COM write stopped.
                execution = restore is null
                    ? await shell.ExecutePlanAsync(plan, fresh.Data, backup.Data, approval, CancellationToken.None)
                    : await shell.RestoreSnapshotAsync(restore, fresh.Data, backup.Data, approval, CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _unknownWrite = true;
                State = AppState.Result;
                return Result<ExecutionResult>.Failure(ErrorCodes.ExecutionUnknown, "执行调用异常，结果待确认，禁止新写入。");
            }
            if (!execution.Ok || execution.Data is null)
            {
                if (execution.Code == ErrorCodes.ExecutionUnknown)
                {
                    _unknownWrite = true;
                    State = AppState.Result;
                }
                return execution;
            }
            LastExecution = execution.Data;
            _unknownWrite = execution.Data.Status == ExecutionStatus.Unknown;
            State = AppState.Result;
            if (execution.Data.Status == ExecutionStatus.Ok && plan.Mode == LayoutMode.Zones)
            {
                try
                {
                    var actual = await shell.ScanDesktopAsync(CancellationToken.None);
                    var consistent = actual.Ok && actual.Data is not null &&
                        actual.Data.Fingerprint == ContractJson.ComputeFingerprint(actual.Data) &&
                        execution.Data.ActualFingerprint == actual.Data.Fingerprint &&
                        plan.TargetCells.All(t => actual.Data.Items.Any(i => i.ItemId == t.ItemId && i.CurrentCell == t.Cell));
                    if (consistent)
                    {
                        var visual = await zones.ShowZonesAsync(plan, new(actual.Data!, execution.Data), CancellationToken.None);
                        VisualState = visual.Ok && visual.Data == VisualState.Z ? VisualState.Z : VisualState.F;
                        VisualError = VisualState == VisualState.Z ? null : ErrorCodes.ZonesUnavailable;
                    }
                    else { VisualState = VisualState.F; VisualError = ErrorCodes.ZonesUnavailable; }
                    if (VisualState == VisualState.F) await zones.HideZonesAsync(CancellationToken.None);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    VisualState = VisualState.F;
                    VisualError = ErrorCodes.ZonesUnavailable;
                    try { await zones.HideZonesAsync(CancellationToken.None); }
                    catch (Exception hideError) when (hideError is not OutOfMemoryException) { /* Preserve the completed icon report. */ }
                }
            }
            return execution;
        }
        finally
        {
            Plan = null;
            _restore = null;
            if (State == AppState.Committing) State = AppState.Scanned;
        }
    });

    public Task<Result<Unit>> CancelPreviewAsync() => Serialized(() =>
    {
        InvalidatePreview();
        return Task.FromResult(Result<Unit>.Success(new Unit(), "已取消预览，未执行位置写入。"));
    });

    public Task<Result<VisualState>> HideZonesAsync() => Serialized(async () =>
    {
        var result = await zones.HideZonesAsync();
        VisualState = result.Ok ? VisualState.N : VisualState.F;
        VisualError = result.Ok ? null : result.Code;
        return result;
    }, allowUnknown: true);

    private void InvalidatePreview()
    {
        Plan = null;
        LastAttemptedPlan = null;
        _restore = null;
        State = Source is null ? AppState.Idle : AppState.Scanned;
    }

    private async Task<Result<T>> Serialized<T>(Func<Task<Result<T>>> action, bool allowUnknown = false)
    {
        if (!await _gate.WaitAsync(0)) return Result<T>.Failure(ErrorCodes.Busy, "另一个操作尚未结束。");
        try
        {
            if (_unknownWrite && !allowUnknown) return Result<T>.Failure(ErrorCodes.ExecutionUnknown, "结果待确认，当前会话不允许继续写入。");
            return await action();
        }
        catch (OperationCanceledException) { InvalidatePreview(); return Result<T>.Failure(ErrorCodes.Cancelled, "已在写入前停止。"); }
        finally { _gate.Release(); }
    }
}
