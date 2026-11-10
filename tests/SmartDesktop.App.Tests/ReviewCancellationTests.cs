using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.App.Tests;

public sealed class ReviewCancellationTests
{
    private sealed class CancelOnHide(CancellationTokenSource cancel) : IZonesOverlay
    {
        public Task<Result<VisualState>> HideZonesAsync(CancellationToken cancellationToken = default)
        {
            cancel.Cancel();
            return Task.FromResult(Result<VisualState>.Success(VisualState.N));
        }
        public Task<Result<VisualState>> ShowZonesAsync(LayoutPlan plan, VerifiedActualState actualState, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<VisualState>.Success(VisualState.Z));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    [Fact]
    public async Task Cancellation_during_visual_hide_still_stops_before_the_write_dispatch()
    {
        var store = new MockStore();
        var shell = new MockShellAdapter(store);
        using var cancel = new CancellationTokenSource();
        var app = new AppCoordinator(shell, new MockPlanner(), store, new CancelOnHide(cancel));
        await app.ScanAsync();
        Assert.True((await app.PreviewAsync(DemoFixture.Template())).Ok);
        Assert.Equal(ErrorCodes.Cancelled, (await app.ConfirmAsync(true, cancel.Token)).Code);
        Assert.Equal(0, shell.WriteCalls);
        Assert.False(app.HasUnknownWrite);
        Assert.Null(app.Plan);
    }
}
