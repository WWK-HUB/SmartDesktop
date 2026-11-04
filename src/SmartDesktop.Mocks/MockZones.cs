using SmartDesktop.Contracts;

namespace SmartDesktop.Mocks;

/// <summary>Records simulated visual state. Never creates a desktop overlay window.</summary>
public sealed class MockZones : IZonesOverlay
{
    public bool FailShow { get; set; }
    public VisualState State { get; private set; } = VisualState.N;
    public int ShowCalls { get; private set; }
    public int HideCalls { get; private set; }
    public Task<Result<VisualState>> ShowZonesAsync(LayoutPlan plan, VerifiedActualState actualState,
        CancellationToken cancellationToken = default)
    {
        ShowCalls++;
        if (FailShow || actualState.Execution.Status != ExecutionStatus.Ok || plan.Mode != LayoutMode.Zones)
        {
            State = VisualState.F;
            return Task.FromResult(Result<VisualState>.Failure(ErrorCodes.ZonesUnavailable, "模拟视觉层不可用，保持隐藏。"));
        }
        State = VisualState.Z;
        return Task.FromResult(Result<VisualState>.Success(State, "仅模拟状态，没有真实桌面分区。"));
    }
    public Task<Result<VisualState>> HideZonesAsync(CancellationToken cancellationToken = default)
    {
        HideCalls++;
        State = VisualState.N;
        return Task.FromResult(Result<VisualState>.Success(State));
    }
    public async ValueTask DisposeAsync() => await HideZonesAsync();
}
