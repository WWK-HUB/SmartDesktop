using SmartDesktop.Contracts;

namespace SmartDesktop.Zones;

/// <summary>D owns the G3 prototype. No desktop window is currently created.</summary>
public sealed class WindowsZonesOverlay : IZonesOverlay
{
    public Task<Result<VisualState>> ShowZonesAsync(LayoutPlan plan, VerifiedActualState actualState,
        CancellationToken cancellationToken = default) => Task.FromResult(Result<VisualState>.Failure(
            ErrorCodes.ZonesUnavailable, "真实 Zones 未实现且未通过 G3，保持隐藏。"));
    public Task<Result<VisualState>> HideZonesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<VisualState>.Success(VisualState.N));
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
