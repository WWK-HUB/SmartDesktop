using SmartDesktop.Contracts;

namespace SmartDesktop.Application;

public delegate Task<Result<OverrideResolution>> PreferenceClassifier(DesktopSnapshot snapshot,
    ManualOverrideSet overrides, UserRuleSet rules, CancellationToken cancellationToken);

/// <summary>Minimal shared orchestration seam for A. UI creates approval only from an explicit confirmation.</summary>
public sealed class AppCoordinator(IShellAdapter shell, IPlanner planner, ISnapshotStore store, IZonesOverlay zones,
    IZonesStateProvider? zonesState = null, PreferenceClassifier? preferenceClassifier = null,
    Func<bool>? showZonesWhenValid = null, Func<bool>? pendingWrite = null,
    Func<DesktopSnapshot, bool, CancellationToken, Task<Result<Unit>>>? unlockWrite = null)
{
    private static readonly ClassificationOptions OfflineOptions = new(false, []);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _unknownWrite;
    private RestorePreview? _restore;
    private LayoutPlan? _visualPlan;
    private ExecutionResult? _visualExecution;
    private Guid? _visualSnapshotId;
    private bool _visualShown;
    public AppState State { get; private set; } = AppState.Idle;
    public VisualState VisualState { get; private set; } = VisualState.N;
    public string? VisualError { get; private set; }
    public DesktopSnapshot? Source { get; private set; }
    public LayoutPlan? Plan { get; private set; }
    public LayoutPlan? LastAttemptedPlan { get; private set; }
    public CategoryAssignment[] Assignments { get; private set; } = [];
    public ExecutionResult? LastExecution { get; private set; }
    public Guid? LastBackupId { get; private set; }
    public bool HasUnknownWrite => _unknownWrite;
    public bool SupportsWriteRecovery => unlockWrite is not null;

    /// <summary>True only after a confirmed, successful Zones layout was verified against a fresh scan.</summary>
    public bool CanShowZones => _visualPlan is not null && _visualExecution is not null;

    public Task<Result<DesktopSnapshot>> ScanAsync(CancellationToken ct = default) => Serialized(async () =>
    {
        InvalidatePreview();
        await InvalidateVisualAsync(ZoneInvalidationReason.EnvironmentChanged);
        Source = null;
        Assignments = [];
        State = AppState.Idle;
        var result = await shell.ScanDesktopAsync(ct);
        _unknownWrite |= pendingWrite?.Invoke() == true;
        if (result.Ok && result.Data is not null)
        {
            Source = result.Data;
            State = AppState.Scanned;
        }
        return result;
    }, allowUnknown: unlockWrite is not null);

    public Task<Result<Unit>> RecoverWriteAsync(bool confirmedTerminated, CancellationToken ct = default) => Serialized(async () =>
    {
        if (!_unknownWrite || !confirmedTerminated || unlockWrite is null)
            return Result<Unit>.Failure(ErrorCodes.ApprovalInvalid, "需要先人工确认前次 Shell 调用已经结束。");
        var scan = await shell.ScanDesktopAsync(ct);
        if (!scan.Ok || scan.Data is null) return Result<Unit>.Failure(scan.Code, scan.Message, scan.TraceId);
        var unlocked = await unlockWrite(scan.Data, true, ct);
        if (!unlocked.Ok) return unlocked;
        _unknownWrite = false;
        Source = null;
        Assignments = [];
        InvalidatePreview();
        await InvalidateVisualAsync(ZoneInvalidationReason.EnvironmentChanged);
        return unlocked;
    }, allowUnknown: true);

    public Task<Result<CategoryAssignment[]>> ClassifyAsync(CancellationToken ct = default) =>
        ClassifyAsync([], OfflineOptions, ct);

    /// <summary>Classifies with explicit manual overrides. Input changes invalidate the old preview and zones.</summary>
    public Task<Result<CategoryAssignment[]>> ClassifyAsync(CategoryAssignment[] overrides, ClassificationOptions options,
        CancellationToken ct = default) => ClassifyWithAsync(
        snapshot => planner.ClassifyAsync(snapshot, overrides ?? [], options ?? OfflineOptions, ct));

    public Task<Result<CategoryAssignment[]>> ClassifyPreferencesAsync(WorkspacePreferences? preferences,
        CancellationToken ct = default) => ClassifyWithAsync(snapshot => ClassifySavedAsync(snapshot, preferences, ct));

    public Task<Result<CategoryAssignment[]>> GetAiBaselineAsync(DesktopSnapshot snapshot,
        WorkspacePreferences? preferences, CancellationToken ct) => ClassifySavedAsync(snapshot, preferences, ct);

    private Task<Result<CategoryAssignment[]>> ClassifyWithAsync(
        Func<DesktopSnapshot, Task<Result<CategoryAssignment[]>>> classify) => Serialized(async () =>
    {
        InvalidatePreview();
        await InvalidateVisualAsync(ZoneInvalidationReason.LayoutChanged);
        Assignments = [];
        if (Source is null) return Result<CategoryAssignment[]>.Failure(ErrorCodes.ScanUnavailable, "请先扫描。");
        State = AppState.Editing;
        var result = await classify(Source);
        if (result.Ok && result.Data is not null) Assignments = ContractJson.Clone(result.Data);
        return result;
    });

    public Task<Result<LayoutPlan>> PreviewAsync(LayoutTemplate template, CancellationToken ct = default) =>
        PreviewAsync(template, [], OfflineOptions, ct);

    /// <summary>Builds a preview from explicit manual overrides; never reuses an older plan or confirmation.</summary>
    public Task<Result<LayoutPlan>> PreviewAsync(LayoutTemplate template, CategoryAssignment[] overrides,
        ClassificationOptions options, CancellationToken ct = default) => PreviewWithAsync(template,
        snapshot => planner.ClassifyAsync(snapshot, overrides ?? [], options ?? OfflineOptions, ct), ct);

    public Task<Result<LayoutPlan>> PreviewPreferencesAsync(LayoutTemplate template, WorkspacePreferences? preferences,
        CancellationToken ct = default) => PreviewWithAsync(template, snapshot => ClassifySavedAsync(snapshot, preferences, ct), ct);

    public Task<Result<LayoutPlan>> PreviewAcceptedAiAsync(Guid snapshotId, string fingerprint,
        LayoutTemplate template, CategoryAssignment[] accepted, AiGroup[] groups, CancellationToken ct = default) =>
        PreviewWithAsync(template, snapshot =>
            Task.FromResult(snapshot.SnapshotId == snapshotId && snapshot.Fingerprint == fingerprint
                ? Result<CategoryAssignment[]>.Success(ContractJson.Clone(accepted))
                : Result<CategoryAssignment[]>.Failure(ErrorCodes.PlanStale, "桌面已变化，请重新分析。")), ct,
            groups.ToDictionary(g => g.Key, g => g.Label, StringComparer.Ordinal));

    private async Task<Result<CategoryAssignment[]>> ClassifySavedAsync(DesktopSnapshot snapshot,
        WorkspacePreferences? preferences, CancellationToken ct)
    {
        if (preferences is null) return await planner.ClassifyAsync(snapshot, [], OfflineOptions, ct);
        if (preferenceClassifier is not null)
        {
            var resolved = await preferenceClassifier(snapshot, preferences.Overrides, preferences.Rules, ct);
            if (!resolved.Ok || resolved.Data is null)
                return Result<CategoryAssignment[]>.Failure(resolved.Code, resolved.Message, resolved.TraceId);
            preferences.SetRejected(resolved.Data.Rejected);
            return Result<CategoryAssignment[]>.Success(resolved.Data.Assignments, traceId: resolved.TraceId);
        }
        var manual = preferences.ResolveAssignments(snapshot);
        return manual.Ok ? await planner.ClassifyAsync(snapshot, manual.Data!, OfflineOptions, ct) : manual;
    }

    private Task<Result<LayoutPlan>> PreviewWithAsync(LayoutTemplate template,
        Func<DesktopSnapshot, Task<Result<CategoryAssignment[]>>> classify, CancellationToken ct,
        IReadOnlyDictionary<string, string>? categoryLabels = null) => Serialized(async () =>
    {
        InvalidatePreview();
        await InvalidateVisualAsync(ZoneInvalidationReason.LayoutChanged);
        if (Source is null) return Result<LayoutPlan>.Failure(ErrorCodes.ScanUnavailable, "请先扫描。");
        State = AppState.Editing;
        var assigned = await classify(Source);
        if (!assigned.Ok || assigned.Data is null) return Result<LayoutPlan>.Failure(assigned.Code, assigned.Message);
        Assignments = ContractJson.Clone(assigned.Data);
        var result = await planner.CreatePlanAsync(Source, assigned.Data, template, ct);
        if (!result.Ok || result.Data is not { } plan) return result;
        if (categoryLabels is not null)
        {
            plan = ContractJson.Seal(plan with
            {
                Zones = plan.Zones.Select(z => categoryLabels.TryGetValue(z.CategoryId, out var label)
                    ? z with { Title = label } : z).ToArray()
            });
            result = Result<LayoutPlan>.Success(plan, result.Message, result.TraceId);
        }
        LastAttemptedPlan = ContractJson.Clone(plan);
        var guard = PlanGuard.Validate(Source, plan);
        if (!guard.Ok) return Result<LayoutPlan>.Failure(guard.Code, guard.Message);
        Plan = plan;
        State = AppState.Preview;
        return result;
    });

    public Task<Result<RestorePreview>> PreviewRestoreAsync(Guid recordId, CancellationToken ct = default) => Serialized(async () =>
    {
        InvalidatePreview();
        await InvalidateVisualAsync(ZoneInvalidationReason.Restore);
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
        if (!guard.Ok)
        {
            InvalidatePreview();
            await InvalidateVisualAsync(ZoneInvalidationReason.LayoutChanged);
            return Result<ExecutionResult>.Failure(guard.Code, guard.Message);
        }
        State = AppState.Committing;
        LastExecution = null;
        LastBackupId = null;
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
            LastBackupId = backup.Data.RecordId;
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
            // Old zone visual belongs to the old layout; a new confirmation is required before re-showing.
            _visualPlan = null;
            _visualExecution = null;
            _visualSnapshotId = null;
            _visualShown = false;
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
                    if (actual.Ok && actual.Data is { } current &&
                        EffectiveZonesGuard.Validate(plan, new(current, execution.Data)).Ok)
                    {
                        _visualPlan = ContractJson.Clone(plan);
                        _visualExecution = ContractJson.Clone(execution.Data);
                        _visualSnapshotId = current.SnapshotId;
                        if (showZonesWhenValid?.Invoke() == false) return execution;
                        var visual = await zones.ShowZonesAsync(plan, new(actual.Data!, execution.Data), CancellationToken.None);
                        VisualState = visual.Ok && visual.Data == VisualState.Z ? VisualState.Z : VisualState.F;
                        _visualShown = VisualState == VisualState.Z;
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
            else if (zonesState is not null)
            {
                // Non-Ok / Native executions invalidate any cached visual without touching the icon report.
                try
                {
                    await zonesState.InvalidateAsync(execution.Data.Status == ExecutionStatus.Ok
                        ? ZoneInvalidationReason.LayoutChanged
                        : ZoneInvalidationReason.ExecutionIncomplete);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { /* Visual cache only. */ }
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

    /// <summary>Re-shows the last confirmed Zones layout after a fresh scan; never writes icon coordinates.</summary>
    public Task<Result<VisualState>> ShowZonesAsync(CancellationToken ct = default) => Serialized(async () =>
    {
        if (_visualPlan is null || _visualExecution is null)
            return Result<VisualState>.Failure(ErrorCodes.ZonesUnavailable, "没有已确认的成功布局；请先完成整理并确认。");
        Result<VisualState> shown;
        try
        {
            var scan = await shell.ScanDesktopAsync(ct);
            if (!scan.Ok || scan.Data is null || scan.Data.SnapshotId != _visualSnapshotId ||
                !EffectiveZonesGuard.Validate(_visualPlan, new(scan.Data, _visualExecution)).Ok)
                return await RejectVisualAsync("当前桌面无法复核，已作废旧分区。");

            if (zonesState is not null && _visualShown)
            {
                var cached = await zonesState.GetEffectiveStateAsync(ct);
                if (!cached.Ok || cached.Data?.UnavailableCode == ErrorCodes.PlanStale)
                    return await RejectVisualAsync("分区适配器已作废旧状态，请先重新整理。");
            }

            shown = await zones.ShowZonesAsync(_visualPlan, new(scan.Data, _visualExecution), ct);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return await RejectVisualAsync("重显时无法核验或显示分区，已作废旧状态。");
        }

        VisualState = shown.Ok && shown.Data == VisualState.Z ? VisualState.Z : VisualState.F;
        _visualShown |= VisualState == VisualState.Z;
        VisualError = VisualState == VisualState.Z ? null : ErrorCodes.ZonesUnavailable;
        if (VisualState == VisualState.F) await TryHideAsync();
        return VisualState == VisualState.Z
            ? Result<VisualState>.Success(VisualState.Z, "分区已重新显示（仅视觉，未写入图标坐标）。")
            : Result<VisualState>.Failure(ErrorCodes.ZonesUnavailable, $"分区未能重新显示：{shown.Message}");
    }, allowUnknown: true);

    /// <summary>Drops the preview and any cached Zones visual after an input change. Never writes coordinates.</summary>
    public Task<Result<Unit>> InvalidateInputsAsync(ZoneInvalidationReason reason = ZoneInvalidationReason.LayoutChanged) =>
        Serialized(async () =>
        {
            InvalidatePreview();
            await InvalidateVisualAsync(reason);
            return Result<Unit>.Success(new Unit(), "输入已改变：旧预览与旧分区已作废，需要重新生成并确认。");
        }, allowUnknown: true);

    public Task<Result<Unit>> InvalidateObservationAsync() => Serialized(async () =>
    {
        Source = null;
        Assignments = [];
        InvalidatePreview();
        await InvalidateVisualAsync(ZoneInvalidationReason.EnvironmentChanged);
        return Result<Unit>.Success(new Unit(), "显示环境或 Explorer 会话已变化，请重新扫描。");
    }, allowUnknown: true);

    private async Task<Result<VisualState>> RejectVisualAsync(string message)
    {
        await InvalidateVisualAsync(ZoneInvalidationReason.EnvironmentChanged);
        VisualState = VisualState.F;
        VisualError = ErrorCodes.ZonesUnavailable;
        return Result<VisualState>.Failure(ErrorCodes.ZonesUnavailable, message);
    }

    private async Task InvalidateVisualAsync(ZoneInvalidationReason reason)
    {
        var hadVisual = _visualPlan is not null || VisualState is VisualState.Z or VisualState.P;
        _visualPlan = null;
        _visualExecution = null;
        _visualSnapshotId = null;
        _visualShown = false;
        if (hadVisual || VisualState != VisualState.N)
        {
            try
            {
                var hidden = await zones.HideZonesAsync();
                VisualState = hidden.Ok ? VisualState.N : VisualState.F;
                VisualError = hidden.Ok ? null : hidden.Code;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                VisualState = VisualState.F;
                VisualError = ErrorCodes.ZonesUnavailable;
            }
        }
        if (zonesState is null) return;
        try { await zonesState.InvalidateAsync(reason); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { /* Visual state only. */ }
    }

    private async Task TryHideAsync()
    {
        try { await zones.HideZonesAsync(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { /* Preserve the failure state. */ }
    }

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
