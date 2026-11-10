using SmartDesktop.Contracts;

namespace SmartDesktop.Zones;

/// <summary>
/// D: Zones B1 state machine (N → P → Z, any failure → hidden F). The overlay only paints its own
/// visual layer; it never moves icons, never writes through the Shell adapter and never takes focus.
/// Every precondition is re-checked against the post-execution state, so a stale or partial result
/// cannot leave a misleading highlight on screen.
/// </summary>
public sealed class WindowsZonesOverlay : IZonesOverlay
{
    private readonly IZonesWindowFactory _factory;
    private readonly ZonesOverlayOptions _options;
    private readonly object _sync = new();
    private IZonesWindow? _window;
    private bool _disposed;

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
    }

    public VisualState State { get; private set; } = VisualState.N;

    public string? LastError { get; private set; }

    public Task<Result<VisualState>> ShowZonesAsync(LayoutPlan plan, VerifiedActualState actualState,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            if (_disposed) return Task.FromResult(Fail("视觉层已释放，保持隐藏。"));
            if (!_options.Enabled)
            {
                HideCore();
                return Task.FromResult(Fail("真实 Zones 尚未启用：需先通过 G3 并显式开启，当前保持 Native。"));
            }

            var invalid = Validate(plan, actualState);
            if (invalid is not null)
            {
                HideCore();
                return Task.FromResult(Fail(invalid));
            }

            try
            {
                State = VisualState.P;
                _window ??= _factory.Create();
                _window.Show(plan.Zones, actualState.Snapshot.Grid);
                State = VisualState.Z;
                LastError = null;
                return Task.FromResult(Result<VisualState>.Success(VisualState.Z, "分区视觉层已显示。"));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                LastError = ex.Message;
                HideCore();
                State = VisualState.F;
                return Task.FromResult(Fail("视觉层显示失败，已隐藏：" +
                    $"{ex.GetType().Name} 0x{ex.HResult:X8} {ex.Message}{FirstFrame(ex)}"));
            }
        }
    }

    public Task<Result<VisualState>> HideZonesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            if (_disposed) return Task.FromResult(Result<VisualState>.Success(VisualState.N, "视觉层已释放。"));

            if (!HideCore()) return Task.FromResult(Fail("视觉层隐藏和释放均未成功，不能确认已经隐藏。"));
            State = VisualState.N;
            LastError = null;
            return Task.FromResult(Result<VisualState>.Success(VisualState.N, "视觉层已隐藏。"));
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_sync)
        {
            if (_disposed) return ValueTask.CompletedTask;
            _disposed = true;
            HideCore();
            var window = _window;
            _window = null;
            if (window is not null)
            {
                try
                {
                    window.Dispose();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    LastError = ex.Message;
                }
            }
            State = VisualState.N;
        }
        return ValueTask.CompletedTask;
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
            _window = null;
            return true;
        }
    }

    private Result<VisualState> Fail(string message)
    {
        State = VisualState.F;
        LastError = message;
        return Result<VisualState>.Failure(ErrorCodes.ZonesUnavailable, message);
    }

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
