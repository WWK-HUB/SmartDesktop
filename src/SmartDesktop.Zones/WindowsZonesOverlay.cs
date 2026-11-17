using SmartDesktop.Contracts;
using System.Windows.Threading;

namespace SmartDesktop.Zones;

/// <summary>
/// D: Zones B1 state machine (N → P → Z, any failure → hidden F). The overlay only paints its own
/// visual layer; it never moves icons, never writes through the Shell adapter and never takes focus.
/// Every precondition is re-checked against the post-execution state, so a stale or partial result
/// cannot leave a misleading highlight on screen.
/// </summary>
public sealed class WindowsZonesOverlay : IZonesOverlay, IZonesStateProvider
{
    private readonly IZonesWindowFactory _factory;
    private readonly ZonesOverlayOptions _options;
    private readonly object _sync = new();
    private IZonesWindow? _window;
    private bool _disposed;
    private readonly Dispatcher? _dispatcher;
    private EffectiveZonesState _effective = new(VisualState.N, null, null, null, null);
    private DateTimeOffset? _invalidatedAt;
    private long _generation;

    /// <summary>Production composition: real WPF window, disabled until G3 passes.</summary>
    public WindowsZonesOverlay() : this(new WpfZonesWindowFactory(), ZonesOverlayOptions.Disabled)
    {
    }

    public WindowsZonesOverlay(ZonesOverlayOptions options) : this(new WpfZonesWindowFactory(), options)
    {
    }

    /// <summary>Test seam: inject the window factory; production callers do not use this overload.</summary>
    public WindowsZonesOverlay(IZonesWindowFactory factory, ZonesOverlayOptions options)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        // Construct the production adapter on the application's STA dispatcher. Calls from async
        // continuations marshal before acquiring _sync, avoiding dispatcher/lock inversion.
        if (factory is WpfZonesWindowFactory)
        {
            var application = System.Windows.Application.Current;
            if (application is not null && !ReferenceEquals(Dispatcher.CurrentDispatcher, application.Dispatcher))
                throw new InvalidOperationException("视觉层必须在应用 UI Dispatcher 构造。");
            _dispatcher = Dispatcher.CurrentDispatcher;
        }
    }

    public VisualState State { get; private set; } = VisualState.N;

    public string? LastError { get; private set; }

    public Task<Result<VisualState>> ShowZonesAsync(LayoutPlan plan, VerifiedActualState actualState,
        CancellationToken cancellationToken = default) => OnOwnerAsync(() => ShowCoreAsync(plan, actualState, cancellationToken));

    private Task<Result<VisualState>> ShowCoreAsync(LayoutPlan plan, VerifiedActualState actualState,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            if (_disposed) return Task.FromResult(Fail("视觉层已结束，不能再次显示。"));
            if (!_options.Enabled)
            {
                HideCore();
                return Task.FromResult(Fail("真实 Zones 尚未启用：需先通过 G3 并显式开启，当前保持 Native。"));
            }

            var invalid = _invalidatedAt is { } after && actualState.Snapshot.CapturedAt <= after
                ? "实际状态早于最近一次失效；请先重新扫描与核验。" : Validate(plan, actualState);
            if (invalid is not null)
            {
                var hidden = HideCore();
                return Task.FromResult(Fail(hidden ? invalid : invalid + " 且不能确认旧视觉层已隐藏。"));
            }

            try
            {
                State = VisualState.P;
                _effective = new(VisualState.P, null, null, null, null);
                var generation = _generation;
                if (_window is null)
                {
                    _window = _factory.Create();
                    if (_window is IZonesEnvironmentWindow monitored) monitored.EnvironmentInvalidated += EnvironmentInvalidated;
                }
                _window.Show(plan.Zones, actualState.Snapshot.Grid);
                if (generation != _generation || !_window.IsVisible)
                {
                    var hidden = HideCore();
                    return Task.FromResult(Fail(hidden ? "显示期间环境已变化，保持隐藏。" : "显示期间环境已变化，且不能确认隐藏。"));
                }
                State = VisualState.Z;
                _effective = new(VisualState.Z, ContractJson.Clone(plan), actualState.Snapshot.SnapshotId,
                    actualState.Snapshot.Fingerprint, null);
                LastError = null;
                return Task.FromResult(Result<VisualState>.Success(VisualState.Z, "分区视觉层已显示。"));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                LastError = ex.Message;
                var hidden = HideCore();
                State = VisualState.F;
                return Task.FromResult(Fail((hidden ? "视觉层显示失败，已隐藏：" : "视觉层显示失败，且不能确认隐藏：") +
                    $"{ex.GetType().Name} 0x{ex.HResult:X8} {ex.Message}{FirstFrame(ex)}"));
            }
        }
    }

    public Task<Result<VisualState>> HideZonesAsync(CancellationToken cancellationToken = default)
        => OnOwnerAsync(() => HideCoreAsync(cancellationToken));

    private Task<Result<VisualState>> HideCoreAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            if (_disposed) return Task.FromResult(State == VisualState.F
                ? Fail("视觉层释放失败，不能确认隐藏；可重试释放。")
                : Result<VisualState>.Success(VisualState.N, "视觉层已释放。"));

            if (!HideCore()) return Task.FromResult(Fail("视觉层隐藏和释放均未成功，不能确认已经隐藏。"));
            State = VisualState.N;
            _effective = _effective with { State = VisualState.N };
            LastError = null;
            return Task.FromResult(Result<VisualState>.Success(VisualState.N, "视觉层已隐藏。"));
        }
    }

    public ValueTask DisposeAsync() => new(OnOwnerAsync(() => { DisposeCore(); return Task.FromResult(true); }));

    private void DisposeCore()
    {
        lock (_sync)
        {
            if (_disposed && _window is null) return;
            _disposed = true;
            HideCore();
            var window = _window;
            if (window is not null)
            {
                Detach(window);
                try
                {
                    window.Dispose();
                    _window = null;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    LastError = ex.Message;
                }
            }
            State = _window?.IsVisible == true ? VisualState.F : VisualState.N;
            _effective = new(State, null, null, null, State == VisualState.F ? ErrorCodes.ZonesUnavailable : null);
        }
    }

    /// <summary>
    /// Hides without throwing. Returns false when neither hide nor disposal can prove invisibility.
    /// </summary>
    private bool HideCore()
    {
        var window = _window;
        if (window is null) return true;
        try
        {
            window.Hide();
            if (window.IsVisible) throw new InvalidOperationException("窗口仍然可见。");
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LastError = ex.Message;
            try
            {
                window.Dispose();
                if (window.IsVisible) return false;
            }
            catch (Exception disposeException) when (disposeException is not OutOfMemoryException)
            {
                LastError = disposeException.Message;
                return false;
            }
            Detach(window);
            _window = null;
            return true;
        }
    }

    private Result<VisualState> Fail(string message)
    {
        State = VisualState.F;
        _effective = new(VisualState.F, null, null, null, ErrorCodes.ZonesUnavailable);
        LastError = message;
        return Result<VisualState>.Failure(ErrorCodes.ZonesUnavailable, message);
    }

    public Task<Result<EffectiveZonesState>> GetEffectiveStateAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync) return Task.FromResult(Result<EffectiveZonesState>.Success(ContractJson.Clone(_effective)));
    }

    public Task<Result<VisualState>> InvalidateAsync(ZoneInvalidationReason reason, CancellationToken cancellationToken = default) =>
        OnOwnerAsync(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (_sync)
            {
                if (!Enum.IsDefined(reason)) return Task.FromResult(Result<VisualState>.Failure(ExtensionErrors.InvalidData, "失效原因无效。"));
                // A failed dispose leaves State=F and a possibly visible window; an unrelated invalidation
                // must not turn that unproven state into N.
                if (_disposed && State == VisualState.F)
                    return Task.FromResult(Fail("视觉层释放失败，不能确认隐藏；请重试释放。"));
                return Task.FromResult(InvalidateCore());
            }
        });

    private Result<VisualState> InvalidateCore()
    {
        _generation++;
        _invalidatedAt = DateTimeOffset.UtcNow;
        var hidden = HideCore();
        State = hidden ? VisualState.N : VisualState.F;
        _effective = new(State, null, null, null, hidden ? ErrorCodes.PlanStale : ErrorCodes.ZonesUnavailable);
        return hidden ? Result<VisualState>.Success(VisualState.N, "旧分区已清除；重新显示需要新扫描核验。") : Fail("无法确认视觉层已隐藏。");
    }

    private void EnvironmentInvalidated() { lock (_sync) { if (!_disposed) InvalidateCore(); } }
    private void Detach(IZonesWindow window)
    { if (window is IZonesEnvironmentWindow monitored) monitored.EnvironmentInvalidated -= EnvironmentInvalidated; }
    private Task<T> OnOwnerAsync<T>(Func<Task<T>> action) => _dispatcher is null || _dispatcher.CheckAccess()
        ? action() : _dispatcher.InvokeAsync(action).Task.Unwrap();

    private static string FirstFrame(Exception ex)
    {
        var frame = ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim();
        return string.IsNullOrEmpty(frame) ? string.Empty : " @ " + frame;
    }

    /// <summary>Only a fully successful, current Zones execution may be painted.</summary>
    private static string? Validate(LayoutPlan plan, VerifiedActualState actualState)
    {
        if (plan.Mode != LayoutMode.Zones) return "计划不是 Zones 模式，不显示分区。";
        if (plan.Status != PlanStatus.Valid || plan.BlockingIssues.Length > 0) return "计划被阻断，不显示分区。";
        if (actualState.Execution.Status != ExecutionStatus.Ok) return "图标写入未全部成功，不显示分区。";
        if (plan.Digest != ContractJson.ComputePlanDigest(plan)) return "计划摘要不一致。";
        if (actualState.Execution.PlanId != plan.PlanId) return "执行报告属于其他计划。";

        var snapshot = actualState.Snapshot;
        if (!string.Equals(snapshot.Fingerprint, ContractJson.ComputeFingerprint(snapshot), StringComparison.Ordinal))
            return "实际状态指纹与内容不一致。";
        if (!string.Equals(actualState.Execution.ActualFingerprint, snapshot.Fingerprint, StringComparison.Ordinal))
            return "执行回读与当前实际状态不一致。";
        if (plan.Zones.Length == 0) return "计划没有可显示的分区。";
        if (plan.Zones.Select(z => z.ZoneId).Distinct(StringComparer.Ordinal).Count() != plan.Zones.Length)
            return "分区编号重复。";

        var grid = snapshot.Grid;
        if (snapshot.SchemaVersion != ContractVersion.Schema || !snapshot.CanWrite || !grid.Calibrated ||
            grid.Origin is null || grid.SpacingX <= 0 || grid.SpacingY <= 0 || grid.Columns <= 0 || grid.Rows <= 0 ||
            grid.Display.MonitorCount != 1 || grid.Display.AutoArrange || !grid.Display.IconsVisible)
            return "实际网格或显示环境不可用。";
        if (plan.TargetCells.Length != snapshot.Items.Length || actualState.Execution.ItemResults.Length != snapshot.Items.Length ||
            plan.TargetCells.Select(t => t.ItemId).Distinct(StringComparer.Ordinal).Count() != snapshot.Items.Length ||
            snapshot.Items.Select(i => i.ItemId).Distinct(StringComparer.Ordinal).Count() != snapshot.Items.Length ||
            actualState.Execution.ItemResults.Select(i => i.ItemId).Distinct(StringComparer.Ordinal).Count() != snapshot.Items.Length ||
            plan.TargetCells.Select(t => t.Cell).Distinct().Count() != snapshot.Items.Length)
            return "目标或逐项回读缺失、重复。";
        for (var a = 0; a < plan.Zones.Length; a++)
            for (var b = a + 1; b < plan.Zones.Length; b++)
            {
                var x = plan.Zones[a]; var y = plan.Zones[b];
                if (x.Col < (long)y.Col + y.Width && y.Col < (long)x.Col + x.Width &&
                    x.Row < (long)y.Row + y.Height && y.Row < (long)x.Row + x.Height) return "分区重叠。";
            }
        foreach (var zone in plan.Zones)
        {
            if (zone.Width <= 0 || zone.Height <= 0 || zone.Col < 0 || zone.Row < 0 ||
                (long)zone.Col + zone.Width > grid.Columns || (long)zone.Row + zone.Height > grid.Rows)
                return "分区越界或尺寸无效。";
        }

        foreach (var target in plan.TargetCells)
        {
            var item = snapshot.Items.FirstOrDefault(i => string.Equals(i.ItemId, target.ItemId, StringComparison.Ordinal));
            if (item is null) return "实际状态缺少计划中的图标。";
            if (target.Cell.Col < 0 || target.Cell.Row < 0 || target.Cell.Col >= grid.Columns || target.Cell.Row >= grid.Rows ||
                item.CurrentCell != target.Cell) return "图标实际位置与计划不一致，不显示分区。";
            if (!actualState.Execution.ItemResults.Any(i => i.ItemId == target.ItemId && i.Status == ExecutionStatus.Ok &&
                i.TargetCell == target.Cell && i.ActualCell == target.Cell)) return "逐项回读与目标位置不一致。";
        }

        return null;
    }
}
