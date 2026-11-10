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
/// B 的真实 Windows Shell 适配器（第 1 阶段：只读）。
/// 扫描走专用 STA 线程的 COM 探针；三个写入/恢复入口在 B-03 之前一律明确拒绝。
/// </summary>
public sealed class WindowsShellAdapter : IShellAdapter, IAsyncDisposable
{
    internal static readonly TimeSpan DefaultScanTimeout = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan DefaultDebounce = TimeSpan.FromMilliseconds(300);

    private readonly SemaphoreSlim _scanGate = new(1, 1);
    private readonly IDesktopProbe _probe;
    private readonly StaDispatcher _dispatcher;
    private readonly SnapshotVersionCache _versions = new();
    private readonly CalibrationCache _calibration = new();
    private readonly EnvironmentChangeMonitor _monitor;
    private readonly TimeSpan _scanTimeout;
    private readonly TimeSpan _debounce;
    private readonly Timer _debounceTimer;
    private MessageWindow? _messageWindow;
    private DesktopSnapshot? _current;
    private volatile bool _stateInvalid;
    private volatile bool _disposed;

    public WindowsShellAdapter()
        : this(new ComDesktopProbe(), DefaultScanTimeout, DefaultDebounce, () => DateTimeOffset.UtcNow, true)
    {
    }

    internal WindowsShellAdapter(IDesktopProbe probe, TimeSpan scanTimeout, TimeSpan debounce,
        Func<DateTimeOffset> clock, bool enableEnvironmentWatch)
    {
        _probe = probe;
        _scanTimeout = scanTimeout;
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

    private async Task<Result<ProbeResult>> ProbeAsync(CancellationToken cancellationToken)
    {
        try
        {
            var probe = await _dispatcher
                .InvokeAsync(() => _probe.Probe(), _scanTimeout, cancellationToken)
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

    public Task<Result<ExecutionResult>> ExecutePlanAsync(LayoutPlan plan, DesktopSnapshot source,
        SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default) =>
        RefuseWrite<ExecutionResult>("ExecutePlan");

    public Task<Result<RestorePreview>> PrepareRestoreAsync(SnapshotRecord target, DesktopSnapshot current,
        CancellationToken cancellationToken = default) =>
        RefuseWrite<RestorePreview>("PrepareRestore");

    public Task<Result<ExecutionResult>> RestoreSnapshotAsync(RestorePreview preview, DesktopSnapshot current,
        SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default) =>
        RefuseWrite<ExecutionResult>("RestoreSnapshot");

    private static Task<Result<T>> RefuseWrite<T>(string operation) =>
        Task.FromResult(Result<T>.Failure(ErrorCodes.NotImplemented,
            $"第 1 阶段（B-01/B-02）只读：{operation} 尚未实现真实写入，禁止调用 SelectAndPositionItems。写入属 B-03。"));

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
