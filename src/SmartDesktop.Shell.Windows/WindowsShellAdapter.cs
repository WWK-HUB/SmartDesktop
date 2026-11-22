using SmartDesktop.Contracts;

namespace SmartDesktop.Shell.Windows;

/// <summary>B-02：一次环境重核验的结果。Changed 为 false 表示当前状态与上一版快照一致。
/// 仅模块内使用；跨模块的失效通知要等后续走公共契约变更流程再加。</summary>
internal sealed record ShellStateChange(
    bool Changed,
    string? PreviousFingerprint,
    string CurrentFingerprint,
    string[] Reasons);

internal sealed record ShellStateInvalidatedEventArgs(uint Message, string? Reason);

/// <summary>
/// B 的 Windows Shell 适配器。扫描和受控写入共用专用 STA。
/// </summary>
public sealed class WindowsShellAdapter : IShellAdapter, IAiDesktopMetadata, IAsyncDisposable
{
    internal static readonly TimeSpan DefaultScanTimeout = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan DefaultWriteTimeout = TimeSpan.FromSeconds(10);
    internal static readonly TimeSpan DefaultDebounce = TimeSpan.FromMilliseconds(300);

    private readonly SemaphoreSlim _scanGate = new(1, 1);
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly IDesktopProbe _probe;
    private readonly IShellWriter _writer;
    private readonly ISnapshotStore? _snapshotStore;
    private readonly StaDispatcher _dispatcher;
    private readonly SnapshotVersionCache _versions = new();
    private readonly CalibrationCache _calibration = new();
    private readonly EnvironmentChangeMonitor _monitor;
    private readonly TimeSpan _scanTimeout;
    private readonly TimeSpan _writeTimeout;
    private readonly TimeSpan _debounce;
    private readonly Timer _debounceTimer;
    private readonly HashSet<Guid> _usedApprovals = [];
    private readonly HashSet<Guid> _executedPlans = [];
    private readonly WriteDiagnostics _diagnostics;
    private readonly WriteInterlock? _writeInterlock;
    private readonly object _writeStateGate = new();
    private MessageWindow? _messageWindow;
    private DesktopSnapshot? _current;
    private volatile bool _stateInvalid;
    private volatile bool _disposed;
    private ShellWriteState _writeState = ShellWriteState.Idle;
    private WriteAttempt? _currentAttempt;
    private Guid? _blockedSnapshotId;
    private string? _blockedTraceId;
    private string? _lastWriteCode;
    private string? _scannedPendingTraceId;
    private long _dispatchedWriteBatches;

    public WindowsShellAdapter()
        : this(new ComDesktopProbe(), new ComShellWriter(), null, DefaultScanTimeout, DefaultWriteTimeout,
            DefaultDebounce, () => DateTimeOffset.UtcNow, true, null)
    {
    }

    /// <summary>B-03：写入前要用持久快照核验本次执行，没有存储时拒绝写入（失败关闭）。</summary>
    public WindowsShellAdapter(ISnapshotStore? snapshotStore)
        : this(new ComDesktopProbe(), new ComShellWriter(), snapshotStore, DefaultScanTimeout,
            DefaultWriteTimeout, DefaultDebounce, () => DateTimeOffset.UtcNow, true, null,
            snapshotStore is null ? null : WriteInterlock.ForCurrentUser())
    {
    }

    /// <summary>B-07：可注入 D-05 诊断日志，记录写入生命周期（写前取消/已发出/超时/结束）。</summary>
    public WindowsShellAdapter(ISnapshotStore? snapshotStore, IDiagnosticLog? diagnostics)
        : this(new ComDesktopProbe(), new ComShellWriter(), snapshotStore, DefaultScanTimeout,
            DefaultWriteTimeout, DefaultDebounce, () => DateTimeOffset.UtcNow, true, diagnostics,
            snapshotStore is null ? null : WriteInterlock.ForCurrentUser())
    {
    }

    internal WindowsShellAdapter(IDesktopProbe probe, TimeSpan scanTimeout, TimeSpan debounce,
        Func<DateTimeOffset> clock, bool enableEnvironmentWatch)
        : this(probe, new ComShellWriter(), null, scanTimeout, DefaultWriteTimeout, debounce, clock,
            enableEnvironmentWatch, null)
    {
    }

    internal WindowsShellAdapter(IDesktopProbe probe, IShellWriter writer, ISnapshotStore? snapshotStore,
        TimeSpan scanTimeout, TimeSpan writeTimeout, TimeSpan debounce, Func<DateTimeOffset> clock,
        bool enableEnvironmentWatch, IDiagnosticLog? diagnostics = null, WriteInterlock? writeInterlock = null)
    {
        _probe = probe;
        _writer = writer;
        _snapshotStore = snapshotStore;
        _diagnostics = new WriteDiagnostics(diagnostics);
        _writeInterlock = writeInterlock;
        _scanTimeout = scanTimeout;
        _writeTimeout = writeTimeout;
        _debounce = debounce;
        _dispatcher = new StaDispatcher("SmartDesktop.Shell.STA");
        _monitor = new EnvironmentChangeMonitor(clock, debounce);
        _debounceTimer = new Timer(_ => OnDebounceElapsed(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        if (enableEnvironmentWatch)
        {
            StartEnvironmentWatch();
        }
    }

    /// <summary>B-02：检测到显示环境或 Explorer 会话变化时触发，只作废旧版本，不触发写入。仅模块内可见。</summary>
    internal event EventHandler<ShellStateInvalidatedEventArgs>? StateInvalidated;

    /// <summary>Signals that the application should discard its observed layout and preview.</summary>
    public event EventHandler? ObservationInvalidated;

    /// <summary>当前是否存在已失效的桌面版本（需要重新扫描）。仅模块内可见。</summary>
    internal bool IsStateInvalid => _stateInvalid;

    internal DesktopSnapshot? CurrentSnapshot => _current;

    internal SnapshotVersionCache Versions => _versions;

    /// <summary>最近一次扫描是否因显示环境变化重新做了网格标定（B-02 证据用）。</summary>
    internal bool LastScanRecalibrated { get; private set; }

    private void StartEnvironmentWatch()
    {
        try
        {
            _messageWindow = _dispatcher
                .InvokeAsync(() => new MessageWindow(OnEnvironmentMessage), TimeSpan.FromSeconds(5))
                .GetAwaiter()
                .GetResult();
        }
        catch (TimeoutException)
        {
            _stateInvalid = true;
        }
        catch (InvalidOperationException)
        {
            _stateInvalid = true;
        }
    }

    private void OnEnvironmentMessage(uint message)
    {
        _monitor.Signal();
        try
        {
            _debounceTimer.Change(_debounce, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // 释放竞态：已释放即不再处理。
        }
    }

    private void OnDebounceElapsed()
    {
        if (_disposed)
        {
            return;
        }

        if (!_monitor.TryInvalidate())
        {
            if (!_monitor.IsDirty) return;
            try
            {
                _debounceTimer.Change(_debounce, Timeout.InfiniteTimeSpan);
            }
            catch (ObjectDisposedException)
            {
                // 同上。
            }

            return;
        }

        _calibration.Invalidate();
        _stateInvalid = true;
        StateInvalidated?.Invoke(this, new ShellStateInvalidatedEventArgs(0, "显示环境或 Explorer 会话可能已变化"));
        ObservationInvalidated?.Invoke(this, EventArgs.Empty);
    }

    public Task<Result<DesktopSnapshot>> ScanDesktopAsync(CancellationToken cancellationToken = default) =>
        SerializeScan(() => ScanCoreAsync(cancellationToken), cancellationToken);

    private async Task<T> SerializeScan<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _scanGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { ObjectDisposedException.ThrowIf(_disposed, this); return await work().ConfigureAwait(false); }
        finally { _scanGate.Release(); }
    }

    private void InvalidateObservedState()
    {
        _stateInvalid = true;
        _versions.Invalidate();
        _calibration.Invalidate();
    }

    private async Task<Result<DesktopSnapshot>> ScanCoreAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _scannedPendingTraceId = ObservePendingWrite();
        var probe = await ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (!probe.Ok)
        {
            InvalidateObservedState();
            return Result<DesktopSnapshot>.Failure(probe.Code, probe.Message, probe.TraceId);
        }

        var built = DesktopSnapshotFactory.Build(probe.Data!, _calibration);
        if (!built.Ok)
        {
            InvalidateObservedState();
            return Result<DesktopSnapshot>.Failure(built.Code, built.Message, built.TraceId);
        }

        var snapshot = built.Data!.Snapshot;
        snapshot = snapshot with { SnapshotId = _versions.Resolve(snapshot.Fingerprint) };
        _current = ContractJson.Clone(snapshot);
        _stateInvalid = false;
        // B-07：扫描本身不解锁——未知写入的锁只能由 TryUnlockAsync（人工确认 + 新快照）解除。
        _monitor.Clear();
        LastScanRecalibrated = built.Data.Recalibrated;

        var message = built.Data.Recalibrated ? "已按新显示环境重新标定网格。" : string.Empty;
        return Result<DesktopSnapshot>.Success(snapshot, message);
    }

    /// <summary>
    /// B-02：重核验当前桌面状态是否仍与上一版快照一致。不产生新版本、不写入位置。
    /// 仅模块内可见；跨模块联调（A 的预览页）要等公共契约变更流程加接口后再开放。
    /// </summary>
    internal Task<Result<ShellStateChange>> CheckForChangesAsync(CancellationToken cancellationToken = default) =>
        SerializeScan(() => CheckCoreAsync(cancellationToken), cancellationToken);

    private async Task<Result<ShellStateChange>> CheckCoreAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var probe = await ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (!probe.Ok)
        {
            InvalidateObservedState();
            return Result<ShellStateChange>.Failure(probe.Code, probe.Message, probe.TraceId);
        }

        var built = DesktopSnapshotFactory.Build(probe.Data!, _calibration);
        if (!built.Ok)
        {
            InvalidateObservedState();
            return Result<ShellStateChange>.Failure(built.Code, built.Message, built.TraceId);
        }

        var current = built.Data!.Snapshot;
        var previous = _current;
        var changed = previous is null ||
                      !string.Equals(previous.Fingerprint, current.Fingerprint, StringComparison.Ordinal);
        var reasons = DescribeChanges(previous, current);
        _monitor.Clear();
        if (changed)
        {
            // Observing an intermediate change permanently invalidates the previous version,
            // even when the desktop later returns to exactly the same coordinates (ADR-0001).
            InvalidateObservedState();
        }
        else
        {
            // 重核验确认状态没变：撤销「待重新扫描」标记，旧版本仍然有效（版本号不重新分配）。
            _stateInvalid = false;
        }

        return Result<ShellStateChange>.Success(new ShellStateChange(
            changed,
            previous?.Fingerprint,
            current.Fingerprint,
            reasons));
    }

    public Task<Result<AiMetadata[]>> ReadAsync(DesktopSnapshot source, string[] selectedIds, CancellationToken ct) =>
        SerializeScan(async () =>
        {
            var probe = await ProbeAsync(ct, paths: true).ConfigureAwait(false);
            if (!probe.Ok) return Result<AiMetadata[]>.Failure(probe.Code, "无法复核桌面元数据，请重新扫描。");
            var current = DesktopSnapshotFactory.Build(probe.Data!, _calibration);
            if (!current.Ok || _stateInvalid || _current?.SnapshotId != source.SnapshotId ||
                current.Data!.Snapshot.Fingerprint != source.Fingerprint)
                return Result<AiMetadata[]>.Failure(ErrorCodes.PlanStale, "桌面已变化，请重新扫描。");

            var byKey = probe.Data!.Items.Where(item => !string.IsNullOrEmpty(item.PersistentKey))
                .GroupBy(item => item.PersistentKey, StringComparer.Ordinal)
                .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
            var selected = selectedIds.ToHashSet(StringComparer.Ordinal);
            return Result<AiMetadata[]>.Success(source.Items.Where(item => selected.Contains(item.ItemId))
                .Select(item => item.PersistentKey is not null && byKey.TryGetValue(item.PersistentKey, out var raw)
                    ? new AiMetadata(item.ItemId, raw.FileSystemPath, raw.ShortcutTarget)
                    : new AiMetadata(item.ItemId, null, null)).ToArray());
        }, ct);

    private async Task<Result<ProbeResult>> ProbeAsync(CancellationToken cancellationToken, bool paths = false)
    {
        try
        {
            var probe = await _dispatcher
                .InvokeAsync(() => paths && _probe is ComDesktopProbe com ? com.ProbeWithMetadata(true) : _probe.Probe(),
                    _scanTimeout, cancellationToken)
                .ConfigureAwait(false);
            return Result<ProbeResult>.Success(probe);
        }
        catch (TimeoutException exception)
        {
            return Result<ProbeResult>.Failure(ErrorCodes.ScanUnavailable, exception.Message);
        }
        catch (ProbeUnavailableException exception)
        {
            return Result<ProbeResult>.Failure(ErrorCodes.ScanUnavailable, exception.Message);
        }
        catch (OperationCanceledException)
        {
            return Result<ProbeResult>.Failure(ErrorCodes.Cancelled, "扫描已取消。");
        }
        catch (ObjectDisposedException exception)
        {
            return Result<ProbeResult>.Failure(ErrorCodes.ScanUnavailable, exception.Message);
        }
        catch (Exception exception)
        {
            // 兜底：任何未预期的运行时异常都不得穿到 UI，统一按「扫描不可用」返回并保留类型名便于定位。
            return Result<ProbeResult>.Failure(ErrorCodes.ScanUnavailable,
                $"{exception.GetType().Name}: {exception.Message}");
        }
    }

    private static string[] DescribeChanges(DesktopSnapshot? previous, DesktopSnapshot current)
    {
        if (previous is null)
        {
            return ["FIRST_SCAN"];
        }

        var reasons = new List<string>();
        var before = previous.Grid.Display;
        var after = current.Grid.Display;
        if (!string.Equals(before.ShellSessionId, after.ShellSessionId, StringComparison.Ordinal))
        {
            reasons.Add("EXPLORER_SESSION_CHANGED");
        }

        if (before.DpiX != after.DpiX || before.DpiY != after.DpiY)
        {
            reasons.Add("DPI_CHANGED");
        }

        if (before.MonitorCount != after.MonitorCount || before.WidthPixels != after.WidthPixels ||
            before.HeightPixels != after.HeightPixels)
        {
            reasons.Add("DISPLAY_CHANGED");
        }

        if (before.AutoArrange != after.AutoArrange || before.IconsVisible != after.IconsVisible)
        {
            reasons.Add("VIEW_FLAGS_CHANGED");
        }

        if (previous.Grid.SpacingX != current.Grid.SpacingX || previous.Grid.SpacingY != current.Grid.SpacingY ||
            previous.Grid.Columns != current.Grid.Columns || previous.Grid.Rows != current.Grid.Rows)
        {
            reasons.Add("GRID_CHANGED");
        }

        if (previous.Items.Length != current.Items.Length)
        {
            reasons.Add("ITEM_SET_CHANGED");
        }

        if (!string.Equals(previous.Fingerprint, current.Fingerprint, StringComparison.Ordinal) && reasons.Count == 0)
        {
            reasons.Add("ITEMS_OR_POSITIONS_CHANGED");
        }

        return reasons.ToArray();
    }

    /// <summary>
    /// B-03：受控执行。顺序固定为「计划校验 → 会话快照校验 → 确认校验 → 持久快照核验 →
    /// 现场环境复核 → 消费确认 → 一次批量写入 → 逐项回读」；任何一步不通过都不产生写入。
    /// </summary>
    public async Task<Result<ExecutionResult>> ExecutePlanAsync(LayoutPlan plan, DesktopSnapshot source,
        SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!await _writeGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            return Result<ExecutionResult>.Failure(ErrorCodes.Busy, "已有一次执行在进行，拒绝并发写入。");
        }

        try
        {
            return await SerializeScan(() => RunAsync(ContractJson.Clone(plan), ContractJson.Clone(source),
                snapshotRef, approval, ApprovalAction.Arrange, SnapshotKind.PreArrange, cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private async Task<Result<ExecutionResult>> RunAsync(LayoutPlan plan, DesktopSnapshot source,
        SnapshotRef snapshotRef, Approval approval, ApprovalAction action, SnapshotKind expectedSnapshotKind,
        CancellationToken cancellationToken, RestorePreview? restore = null)
    {
        if (WriteStatus.State == ShellWriteState.Blocked)
        {
            return Result<ExecutionResult>.Failure(ErrorCodes.ExecutionUnknown,
                GuidanceFor(ShellWriteState.Blocked), WriteStatus.TraceId);
        }

        var guard = PlanGuard.Validate(source, plan);
        if (!guard.Ok)
        {
            return Result<ExecutionResult>.Failure(guard.Code, guard.Message);
        }

        if (_stateInvalid)
        {
            return Result<ExecutionResult>.Failure(ErrorCodes.PlanStale, "桌面状态已失效，请重新扫描并重新确认。");
        }

        if (_current is null || !PlanGuard.SameState(source, _current))
        {
            return Result<ExecutionResult>.Failure(ErrorCodes.PlanStale, "源快照与当前观察到的桌面不一致，请重新扫描。");
        }

        if (_executedPlans.Contains(plan.PlanId))
        {
            return Result<ExecutionResult>.Failure(ErrorCodes.PlanBlocked, "该计划已经执行过，不能重复执行。");
        }

        var approvalProblem = ValidateApproval(plan, source, approval, action);
        if (approvalProblem is not null)
        {
            return Result<ExecutionResult>.Failure(ErrorCodes.ApprovalInvalid, approvalProblem);
        }

        var snapshotProblem = await VerifyPreExecutionSnapshotAsync(snapshotRef, source, expectedSnapshotKind,
                cancellationToken)
            .ConfigureAwait(false);
        if (snapshotProblem is not null)
        {
            return Result<ExecutionResult>.Failure(snapshotProblem.Value.Code, snapshotProblem.Value.Message);
        }

        if (restore is not null)
        {
            var history = await _snapshotStore!.LoadSnapshotAsync(restore.TargetRecordId, cancellationToken).ConfigureAwait(false);
            if (!history.Ok || history.Data is null || history.Data.RecordId != restore.TargetRecordId)
                return Result<ExecutionResult>.Failure(ErrorCodes.RestoreConflict, "恢复目标快照已删除或无法复读。");
            var rebuilt = await PrepareRestoreAsync(history.Data, source, cancellationToken).ConfigureAwait(false);
            if (!rebuilt.Ok || rebuilt.Data is null || rebuilt.Data.Plan.Digest != plan.Digest ||
                !rebuilt.Data.Matches.SequenceEqual(restore.Matches))
                return Result<ExecutionResult>.Failure(ErrorCodes.RestoreConflict, "恢复目标或身份映射已变化，请重新预览。");
        }

        cancellationToken.ThrowIfCancellationRequested();
        // 到这里才消费确认与计划：即使结果未知，也不允许用同一确认重试（ADR-0001 第 11 条）。
        _usedApprovals.Add(approval.ApprovalId);
        _executedPlans.Add(plan.PlanId);

        var attempt = new WriteAttempt(action == ApprovalAction.Restore ? "restore" : "execute",
            Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow, source.SnapshotId,
            () => Interlocked.Increment(ref _dispatchedWriteBatches));
        await BeginAttemptAsync(attempt, plan.TargetCells.Length).ConfigureAwait(false);

        ShellWriteOutcome outcome;
        try
        {
            outcome = await _dispatcher.InvokeAsync(() =>
            {
                try
                {
                    return _writeInterlock is null
                        ? WriteWithVerifiedEnvironment(plan, source, attempt)
                        : _writeInterlock.Run(attempt, () => WriteWithVerifiedEnvironment(plan, source, attempt));
                }
                finally
                {
                    attempt.MarkFinished();
                }
            }, _writeTimeout, cancellationToken, attempt.MarkStarted, attempt.Abandon).ConfigureAwait(false);
        }
        catch (PendingShellWriteException exception)
        {
            ObservePendingWrite(exception.TraceId);
            return Result<ExecutionResult>.Failure(ErrorCodes.ExecutionUnknown,
                GuidanceFor(ShellWriteState.Blocked), exception.TraceId);
        }
        catch (Exception exception)
        {
            if (attempt.Sent)
            {
                return await ReportUnknownAsync(plan, attempt).ConfigureAwait(false);
            }

            var (code, message) = exception switch
            {
                TimeoutException => (ErrorCodes.ShellWriteFailed, "写入调用在发出前超时，请重新确认后再试。"),
                ProbeUnavailableException => (ErrorCodes.PlanStale, exception.Message),
                OperationCanceledException => (ErrorCodes.Cancelled, "写入调用在发出前取消。"),
                IOException or UnauthorizedAccessException or InvalidDataException =>
                    (ErrorCodes.ShellWriteFailed, "无法取得或写入 Shell 写入锁，请检查是否有其他实例或本机数据目录异常。"),
                _ => (ErrorCodes.ShellWriteFailed, exception.GetType().Name)
            };
            if (code == ErrorCodes.PlanStale) InvalidateObservedState();
            await CompleteAttemptAsync(attempt, code).ConfigureAwait(false);
            return Result<ExecutionResult>.Failure(code, message, attempt.TraceId);
        }

        if (outcome.Status == ExecutionStatus.Unknown ||
            (attempt.Sent && !TryClearPendingWrite(attempt.TraceId)))
        {
            return await ReportUnknownAsync(plan, attempt).ConfigureAwait(false);
        }

        var codeAfterWrite = outcome.FailureCode ?? ErrorCodes.Ok;
        if (codeAfterWrite == ErrorCodes.PlanStale) InvalidateObservedState();
        await CompleteAttemptAsync(attempt, codeAfterWrite).ConfigureAwait(false);
        if (!outcome.Sent && outcome.Status != ExecutionStatus.Ok)
        {
            return Result<ExecutionResult>.Failure(outcome.FailureCode ?? ErrorCodes.ShellWriteFailed,
                outcome.FailureMessage ?? "没有发出写入调用。", attempt.TraceId);
        }

        var actualFingerprint = outcome.Sent
            ? await RefreshAfterWriteAsync(cancellationToken).ConfigureAwait(false) : source.Fingerprint;
        var items = outcome.Items
            .Select(item => new ItemExecutionResult(item.ItemId, item.TargetCell, item.ActualCell, item.Status,
                item.ErrorCode))
            .ToArray();
        var result = new ExecutionResult(plan.PlanId, outcome.Status, items, attempt.TraceId, actualFingerprint);
        return Result<ExecutionResult>.Success(result, outcome.FailureMessage ?? string.Empty, attempt.TraceId);
    }

    private ShellWriteOutcome WriteWithVerifiedEnvironment(LayoutPlan plan, DesktopSnapshot source, WriteAttempt attempt)
    {
        // Verify after taking the persistent lock so another instance cannot write between verification and dispatch.
        var built = DesktopSnapshotFactory.Build(_probe.Probe(), _calibration);
        if (!built.Ok || built.Data!.Snapshot.Fingerprint != source.Fingerprint)
        {
            return new ShellWriteOutcome(false, ExecutionStatus.Failed, [], ErrorCodes.PlanStale,
                "写入前现场复核失败或桌面已变化，请重新扫描。");
        }

        return _writer.Write(plan, source, attempt);
    }

    internal ShellWriteStatus WriteStatus
    {
        get
        {
            lock (_writeStateGate)
            {
                var state = _writeState == ShellWriteState.Sending && _currentAttempt?.InFlight == true
                    ? ShellWriteState.InFlight : _writeState;
                return new ShellWriteStatus(state, _currentAttempt?.CallId,
                    _currentAttempt?.TraceId ?? _blockedTraceId, _currentAttempt?.StartedUtc,
                    _currentAttempt?.Sent ?? (_blockedTraceId is not null), _lastWriteCode, GuidanceFor(state));
            }
        }
    }

    /// <summary>Reports whether the last scan or write found a pending operation requiring recovery.</summary>
    public bool HasPendingWrite => WriteStatus.State == ShellWriteState.Blocked;
    public long DispatchedWriteBatches => Interlocked.Read(ref _dispatchedWriteBatches);

    private static string GuidanceFor(ShellWriteState state) => state switch
    {
        ShellWriteState.Blocked =>
            "上一次写入结果未知：请确认前次 Shell 调用已结束，重新扫描，再用最新快照显式解锁。重启应用不会解锁。",
        ShellWriteState.Sending or ShellWriteState.InFlight =>
            "写入正在执行，请等待结果；此时不接受新的写入。",
        _ => "空闲，可以开始新的扫描与写入。"
    };

    public Task<Result<Unit>> TryUnlockAsync(DesktopSnapshot freshSnapshot,
        bool confirmedPreviousCallTerminated, CancellationToken cancellationToken = default)
    {
        return SerializeScan(async () =>
        {
            string traceId;
            lock (_writeStateGate)
            {
                if (_writeState != ShellWriteState.Blocked)
                {
                    return Result<Unit>.Failure(ErrorCodes.PlanBlocked, "当前没有待解锁的未知写入。");
                }

                traceId = _blockedTraceId!;
                if (_currentAttempt?.InFlight == true)
                {
                    return Result<Unit>.Failure(ErrorCodes.Busy, "上一次写入仍在执行中，不能解锁。", traceId);
                }

                if (!confirmedPreviousCallTerminated)
                {
                    return Result<Unit>.Failure(ErrorCodes.PlanBlocked,
                        "必须先人工确认前次 Shell 调用已终止，才能解锁。", traceId);
                }

                if (_stateInvalid || _monitor.IsDirty || _current is null ||
                    _blockedSnapshotId == freshSnapshot.SnapshotId || !PlanGuard.SameState(_current, freshSnapshot) ||
                    (_writeInterlock is not null && _scannedPendingTraceId != traceId))
                {
                    return Result<Unit>.Failure(ErrorCodes.PlanStale, "请先重新扫描，再用最新快照解锁。", traceId);
                }

                if (!TryClearPendingWrite(traceId))
                {
                    return Result<Unit>.Failure(ErrorCodes.ExecutionUnknown,
                        "无法解除 Shell 写入锁，请确认前次调用与其他实例已经结束，然后重新扫描。", traceId);
                }

                _writeState = ShellWriteState.Idle;
                _currentAttempt = null;
                _blockedSnapshotId = null;
                _blockedTraceId = null;
                _scannedPendingTraceId = null;
                _lastWriteCode = ErrorCodes.Ok;
            }

            InvalidateObservedState();
            await _diagnostics.WriteAsync(traceId, DiagnosticLevel.Warning, "lifecycle",
                ErrorCodes.Ok, freshSnapshot.Items.Length, cancellationToken).ConfigureAwait(false);
            return Result<Unit>.Success(new Unit(), "已解锁：请重新扫描、重新确认后再写入。", traceId);
        }, cancellationToken);
    }

    private bool TryClearPendingWrite(string traceId)
    {
        try
        {
            return _writeInterlock?.TryClear(traceId) ?? true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    private string? ObservePendingWrite()
    {
        if (_writeInterlock is null) return null;
        try
        {
            var traceId = _writeInterlock.ReadPending();
            if (traceId is not null) ObservePendingWrite(traceId);
            return traceId;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // Read-only scans can still proceed. Clearing or starting a write requires the interlock.
            return null;
        }
    }

    private void ObservePendingWrite(string traceId)
    {
        lock (_writeStateGate)
        {
            if (_blockedTraceId == traceId) return;
            _writeState = ShellWriteState.Blocked;
            _currentAttempt = null;
            _blockedSnapshotId = _current?.SnapshotId;
            _blockedTraceId = traceId;
            _lastWriteCode = ErrorCodes.ExecutionUnknown;
        }

        InvalidateObservedState();
    }

    private async Task BeginAttemptAsync(WriteAttempt attempt, int itemCount)
    {
        lock (_writeStateGate)
        {
            _currentAttempt = attempt;
            _writeState = ShellWriteState.Sending;
            _lastWriteCode = null;
        }

        await _diagnostics.WriteAsync(attempt.TraceId, DiagnosticLevel.Information, "lifecycle",
            ErrorCodes.Busy, itemCount).ConfigureAwait(false);
    }

    private async Task CompleteAttemptAsync(WriteAttempt attempt, string code)
    {
        lock (_writeStateGate)
        {
            _writeState = ShellWriteState.Idle;
            _lastWriteCode = code;
            _currentAttempt = null;
        }

        await _diagnostics.WriteAsync(attempt.TraceId,
            code == ErrorCodes.Ok ? DiagnosticLevel.Information : DiagnosticLevel.Error,
            attempt.Operation, code, null).ConfigureAwait(false);
    }

    private async Task<Result<ExecutionResult>> ReportUnknownAsync(LayoutPlan plan, WriteAttempt attempt)
    {
        lock (_writeStateGate)
        {
            _writeState = ShellWriteState.Blocked;
            _blockedSnapshotId = attempt.SourceSnapshotId;
            _blockedTraceId = attempt.TraceId;
            _lastWriteCode = ErrorCodes.ExecutionUnknown;
        }

        InvalidateObservedState();
        await _diagnostics.WriteAsync(attempt.TraceId, DiagnosticLevel.Error, attempt.Operation,
            ErrorCodes.ExecutionUnknown, null).ConfigureAwait(false);
        var items = plan.TargetCells.Select(target => new ItemExecutionResult(target.ItemId, target.Cell,
            null, ExecutionStatus.Unknown, ErrorCodes.ExecutionUnknown)).ToArray();
        var result = new ExecutionResult(plan.PlanId, ExecutionStatus.Unknown, items, attempt.TraceId, null);
        return Result<ExecutionResult>.Success(result, GuidanceFor(ShellWriteState.Blocked), attempt.TraceId);
    }

    private string? ValidateApproval(LayoutPlan plan, DesktopSnapshot source, Approval approval, ApprovalAction action)
    {
        if (approval.ApprovalId == Guid.Empty || approval.Used)
        {
            return "确认不存在或已使用。";
        }

        if (_usedApprovals.Contains(approval.ApprovalId))
        {
            return "同一确认不能重复使用。";
        }

        if (approval.Action != action)
        {
            return "确认类型与本次操作不匹配。";
        }

        if (approval.PlanId != plan.PlanId || approval.SourceSnapshotId != source.SnapshotId)
        {
            return "确认没有绑定到本次计划或本次快照。";
        }

        if (!string.Equals(approval.Digest, plan.Digest, StringComparison.Ordinal))
        {
            return "确认摘要与计划摘要不一致（计划可能已被修改）。";
        }

        return null;
    }

    private async Task<(string Code, string Message)?> VerifyPreExecutionSnapshotAsync(SnapshotRef reference,
        DesktopSnapshot source, SnapshotKind expectedKind, CancellationToken cancellationToken)
    {
        if (_snapshotStore is null)
        {
            return (ErrorCodes.SnapshotSaveFailed, "未配置快照存储，无法核验执行前快照；按失败关闭处理。");
        }

        var saved = await _snapshotStore.LoadSnapshotAsync(reference.RecordId, cancellationToken)
            .ConfigureAwait(false);
        if (!saved.Ok || saved.Data is null)
        {
            return (ErrorCodes.SnapshotSaveFailed, $"执行前快照不可读取：{saved.Message}");
        }

        var record = saved.Data;
        if (!string.Equals(record.Checksum, reference.Checksum, StringComparison.Ordinal) ||
            !string.Equals(ContractJson.Checksum(record with { Checksum = string.Empty }), record.Checksum,
                StringComparison.Ordinal))
        {
            return (ErrorCodes.SnapshotSaveFailed, "执行前快照校验和不匹配（可能已损坏）。");
        }

        if (reference.RecordId == Guid.Empty || record.RecordId != reference.RecordId ||
            record.SavedAtUtc != reference.SavedAtUtc || record.SchemaVersion != ContractVersion.Schema ||
            record.Kind != expectedKind || reference.SourceSnapshotId != source.SnapshotId ||
            !PlanGuard.SameState(source, record.Snapshot))
        {
            return (ErrorCodes.SnapshotSaveFailed, "执行前快照与本次源快照不一致，或快照种类不符。");
        }

        return null;
    }

    private async Task<string?> RefreshAfterWriteAsync(CancellationToken cancellationToken)
    {
        try
        {
            var probe = await ProbeAsync(cancellationToken).ConfigureAwait(false);
            if (!probe.Ok)
            {
                InvalidateObservedState();
                return null;
            }

            var built = DesktopSnapshotFactory.Build(probe.Data!, _calibration);
            if (!built.Ok)
            {
                InvalidateObservedState();
                return null;
            }

            var snapshot = built.Data!.Snapshot;
            snapshot = snapshot with { SnapshotId = _versions.Resolve(snapshot.Fingerprint) };
            _current = ContractJson.Clone(snapshot);
            _stateInvalid = false;
            _monitor.Clear();
            return snapshot.Fingerprint;
        }
        catch (Exception)
        {
            InvalidateObservedState();
            return null;
        }
    }


    /// <summary>
    /// B-04：恢复预览（只读）。用 persistentKey 唯一核验身份、目标占位与显示环境，
    /// 任何一项不能可靠映射都阻断，不做「尽力而为」。
    /// </summary>
    public Task<Result<RestorePreview>> PrepareRestoreAsync(SnapshotRecord target, DesktopSnapshot current,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (!string.Equals(ContractJson.Checksum(target with { Checksum = string.Empty }), target.Checksum,
                StringComparison.Ordinal))
        {
            return Task.FromResult(Result<RestorePreview>.Failure(ErrorCodes.StorageCorrupt,
                "快照校验失败（记录可能已损坏）。"));
        }

        if (target.SchemaVersion != ContractVersion.Schema || target.Snapshot.SchemaVersion != ContractVersion.Schema ||
            target.Snapshot.Fingerprint != ContractJson.ComputeFingerprint(target.Snapshot) ||
            target.Snapshot.Items.Length == 0)
        {
            return Task.FromResult(Result<RestorePreview>.Failure(ErrorCodes.StorageCorrupt,
                "历史快照版本、内容指纹或图标集合无效，无法恢复。"));
        }

        // 跨会话恢复：Explorer 重启后 ShellSessionId 必然变化，不能因此拒绝；
        // 但显示器数、分辨率、DPI、格距、视图标志这些「显示参数」变化时必须拒绝自动恢复。
        if (!SameDisplayEnvironment(target.Snapshot.Grid, current.Grid))
        {
            return Task.FromResult(Result<RestorePreview>.Failure(ErrorCodes.RestoreConflict,
                "显示环境（分辨率/DPI/格距/显示器）与快照不一致，拒绝自动恢复；请重新扫描并重新规划。"));
        }

        var cells = new Dictionary<string, Cell>(StringComparer.Ordinal);
        foreach (var item in current.Items)
        {
            if (item.CurrentCell is not null)
            {
                cells[item.ItemId] = item.CurrentCell;
            }
        }

        var matches = new List<RestoreMatch>(target.Snapshot.Items.Length);
        foreach (var historical in target.Snapshot.Items)
        {
            if (historical.CurrentCell is null || string.IsNullOrEmpty(historical.PersistentKey))
            {
                return Task.FromResult(Result<RestorePreview>.Failure(ErrorCodes.RestoreIdentityMismatch,
                    "历史项缺少位置或持久身份，拒绝恢复。"));
            }

            var candidates = current.Items
                .Where(item => string.Equals(item.PersistentKey, historical.PersistentKey, StringComparison.Ordinal))
                .ToArray();
            var duplicatesInHistory = target.Snapshot.Items
                .Count(item => string.Equals(item.PersistentKey, historical.PersistentKey, StringComparison.Ordinal));

            if (candidates.Length != 1 || duplicatesInHistory != 1 || candidates[0].Kind != historical.Kind)
            {
                return Task.FromResult(Result<RestorePreview>.Failure(ErrorCodes.RestoreIdentityMismatch,
                    "历史项与当前桌面无法唯一对应（缺失、同名不同身份或类型变化），拒绝恢复。"));
            }

            cells[candidates[0].ItemId] = historical.CurrentCell;
            matches.Add(new RestoreMatch(historical.ItemId, candidates[0].ItemId, historical.PersistentKey));
        }

        var plan = ContractJson.Seal(new LayoutPlan(Guid.NewGuid(), current.SnapshotId, current.Fingerprint,
            LayoutMode.Native, cells.Select(pair => new TargetCell(pair.Key, pair.Value)).ToArray(), [],
            PlanStatus.Valid, [], [], string.Empty, []));

        var guard = PlanGuard.Validate(current, plan);
        if (!guard.Ok)
        {
            return Task.FromResult(Result<RestorePreview>.Failure(ErrorCodes.RestoreConflict, guard.Message));
        }

        return Task.FromResult(Result<RestorePreview>.Success(
            new RestorePreview(target.RecordId, plan, matches.ToArray())));
    }

    /// <summary>
    /// B-04：恢复执行。复用 B-03 的受控写入管线，但计划来自恢复预览，
    /// 且执行前快照必须是 PreRestore（恢复前再备份），确认必须是 Restore。
    /// </summary>
    public async Task<Result<ExecutionResult>> RestoreSnapshotAsync(RestorePreview preview, DesktopSnapshot current,
        SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (preview is null || preview.Matches.Length == 0)
        {
            return Result<ExecutionResult>.Failure(ErrorCodes.RestoreConflict, "缺少有效的恢复预览。");
        }

        if (!await _writeGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            return Result<ExecutionResult>.Failure(ErrorCodes.Busy, "已有一次执行在进行，拒绝并发写入。");
        }

        try
        {
            var frozen = ContractJson.Clone(preview);
            return await SerializeScan(() => RunAsync(frozen.Plan, ContractJson.Clone(current),
                snapshotRef, approval, ApprovalAction.Restore, SnapshotKind.PreRestore, cancellationToken, frozen),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>
    /// 恢复时的环境边界：只比较稳定显示参数，忽略 Shell 会话标识（Explorer 重启后它会变）。
    /// 分辨率/DPI/格距/显示器数任一变化都视为不可可靠映射。
    /// </summary>
    private static bool SameDisplayEnvironment(DesktopGrid left, DesktopGrid right)
    {
        var a = left.Display;
        var b = right.Display;
        return left.Columns == right.Columns
               && left.Rows == right.Rows
               && left.SpacingX == right.SpacingX
               && left.SpacingY == right.SpacingY
               && Equals(left.Origin, right.Origin)
               && a.MonitorCount == b.MonitorCount
               && a.WidthPixels == b.WidthPixels
               && a.HeightPixels == b.HeightPixels
               && a.DpiX == b.DpiX
               && a.DpiY == b.DpiY
               && a.AutoArrange == b.AutoArrange
               && a.IconsVisible == b.IconsVisible;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _debounceTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _debounceTimer.Dispose();
        _monitor.Dispose();

        var window = _messageWindow;
        _messageWindow = null;
        if (window is not null && !_dispatcher.IsShutdown)
        {
            try
            {
                await _dispatcher.InvokeAsync(window.Dispose, TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // 释放路径不再抛出。
            }
            catch (ObjectDisposedException)
            {
                // 同上。
            }
        }

        await _dispatcher.DisposeAsync().ConfigureAwait(false);
        _probe.Dispose();
        GC.SuppressFinalize(this);
    }
}
