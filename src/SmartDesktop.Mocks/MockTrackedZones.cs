using SmartDesktop.Contracts;

namespace SmartDesktop.Mocks;

/// <summary>Optional next-phase visual-state seam. Never creates an overlay or calls Shell.</summary>
public sealed class MockTrackedZones : IZonesOverlay, IZonesStateProvider
{
    private readonly MockZones _visual = new();
    private EffectiveZonesState _state = new(VisualState.N, null, null, null, null);
    private bool _disposed;
    public bool FailShow { get => _visual.FailShow; set => _visual.FailShow = value; }
    public async Task<Result<VisualState>> ShowZonesAsync(LayoutPlan plan, VerifiedActualState actualState,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_disposed) return Result<VisualState>.Failure(ErrorCodes.ZonesUnavailable, "Mock视觉层已释放，不能再次显示。");
        var valid = EffectiveZonesGuard.Validate(plan, actualState);
        if (!valid.Ok)
        {
            await _visual.HideZonesAsync(CancellationToken.None);
            _state = new(VisualState.F, null, null, null, valid.Code);
            return Result<VisualState>.Failure(valid.Code, valid.Message);
        }
        _state = new(VisualState.P, null, null, null, null);
        var result = await _visual.ShowZonesAsync(plan, actualState, cancellationToken);
        if (!result.Ok)
        {
            await _visual.HideZonesAsync(CancellationToken.None);
            _state = new(VisualState.F, null, null, null, result.Code);
            return result;
        }
        _state = new(VisualState.Z, ContractJson.Clone(plan), actualState.Snapshot.SnapshotId,
            actualState.Snapshot.Fingerprint, null);
        return result;
    }
    public async Task<Result<VisualState>> HideZonesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = await _visual.HideZonesAsync(cancellationToken);
        _state = _state with { State = VisualState.N };
        return result;
    }
    public Task<Result<EffectiveZonesState>> GetEffectiveStateAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Result<EffectiveZonesState>.Success(ContractJson.Clone(_state), "Mock缓存；复用前仍须与新扫描复核，不是写入许可。"));
    }
    public async Task<Result<VisualState>> InvalidateAsync(ZoneInvalidationReason reason, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(reason)) return Result<VisualState>.Failure(ExtensionErrors.InvalidData, "失效原因无效。");
        await _visual.HideZonesAsync(cancellationToken);
        _state = new(VisualState.N, null, null, null, ErrorCodes.PlanStale);
        return Result<VisualState>.Success(VisualState.N, "Mock：旧分区已失效，不触发图标写入。");
    }
    public async ValueTask DisposeAsync()
    {
        await InvalidateAsync(ZoneInvalidationReason.SessionEnded);
        _disposed = true;
    }
}
