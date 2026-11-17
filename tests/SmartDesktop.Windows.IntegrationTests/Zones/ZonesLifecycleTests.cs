using SmartDesktop.Contracts;
using SmartDesktop.Zones;

namespace SmartDesktop.Windows.IntegrationTests.Zones;

public sealed class ZonesLifecycleTests
{
    [Fact]
    public async Task Pure_hide_preserves_cloned_visual_state_but_environment_change_clears_it()
    {
        var factory = new MonitoredFactory();
        await using var overlay = new WindowsZonesOverlay(factory, ZonesOverlayOptions.Prototype);
        var snapshot = ZonesFixture.Snapshot(); var plan = ZonesFixture.Plan(snapshot);
        Assert.True((await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot))).Ok);
        await overlay.HideZonesAsync();
        var hidden = (await overlay.GetEffectiveStateAsync()).Data!;
        Assert.Equal(VisualState.N, hidden.State);
        Assert.Equal(plan.PlanId, hidden.ConfirmedPlan!.PlanId);
        hidden.ConfirmedPlan.Zones[0] = hidden.ConfirmedPlan.Zones[0] with { Title = "mutated" };
        Assert.NotEqual("mutated", (await overlay.GetEffectiveStateAsync()).Data!.ConfirmedPlan!.Zones[0].Title);
        factory.Window.Signal();
        Assert.Null((await overlay.GetEffectiveStateAsync()).Data!.ConfirmedPlan);
        Assert.False((await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot))).Ok);
        Assert.False(factory.Window.IsVisible);
        var fresh = snapshot with { SnapshotId = Guid.NewGuid(), CapturedAt = DateTimeOffset.UtcNow.AddTicks(1) };
        var freshPlan = ZonesFixture.Plan(fresh);
        Assert.True((await overlay.ShowZonesAsync(freshPlan, ZonesFixture.State(freshPlan, fresh))).Ok);
    }

    [Theory]
    [InlineData(ZoneInvalidationReason.LayoutChanged)]
    [InlineData(ZoneInvalidationReason.ExecutionIncomplete)]
    [InlineData(ZoneInvalidationReason.Restore)]
    [InlineData(ZoneInvalidationReason.EnvironmentChanged)]
    [InlineData(ZoneInvalidationReason.SessionEnded)]
    public async Task Every_invalidation_hides_and_refuses_old_state(ZoneInvalidationReason reason)
    {
        var factory = new MonitoredFactory();
        await using var overlay = new WindowsZonesOverlay(factory, ZonesOverlayOptions.Prototype);
        var snapshot = ZonesFixture.Snapshot(); var plan = ZonesFixture.Plan(snapshot);
        await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot));
        Assert.True((await overlay.InvalidateAsync(reason)).Ok);
        Assert.False(factory.Window.IsVisible);
        Assert.Null((await overlay.GetEffectiveStateAsync()).Data!.ConfirmedPlan);
        Assert.False((await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot))).Ok);
    }

    [Fact]
    public async Task Reentrant_environment_event_during_show_cannot_be_overwritten_by_success()
    {
        var factory = new MonitoredFactory();
        factory.Window.SignalDuringShow = true;
        await using var overlay = new WindowsZonesOverlay(factory, ZonesOverlayOptions.Prototype);
        var snapshot = ZonesFixture.Snapshot(); var plan = ZonesFixture.Plan(snapshot);
        Assert.False((await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot))).Ok);
        Assert.False(factory.Window.IsVisible);
        Assert.Null((await overlay.GetEffectiveStateAsync()).Data!.ConfirmedPlan);
    }

    [Fact]
    public async Task Hundred_cycles_then_disposal_release_subscription_and_ignore_late_events()
    {
        var factory = new MonitoredFactory();
        var overlay = new WindowsZonesOverlay(factory, ZonesOverlayOptions.Prototype);
        var snapshot = ZonesFixture.Snapshot(); var plan = ZonesFixture.Plan(snapshot);
        for (var i = 0; i < 100; i++)
        {
            Assert.True((await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot))).Ok);
            Assert.True((await overlay.HideZonesAsync()).Ok);
        }
        Assert.Equal(1, factory.Created);
        Assert.Equal(1, factory.Window.Subscribers);
        await overlay.DisposeAsync(); await overlay.DisposeAsync();
        Assert.False(factory.Window.IsVisible);
        Assert.Equal(0, factory.Window.Subscribers);
        Assert.Equal(1, factory.Window.Disposals);
        factory.Window.Signal();
        Assert.Equal(VisualState.N, (await overlay.GetEffectiveStateAsync()).Data!.State);
        Assert.Null((await overlay.GetEffectiveStateAsync()).Data!.ConfirmedPlan);
    }

    [Fact]
    public async Task Disposal_failure_never_reports_hidden_success()
    {
        var factory = new FakeZonesWindowFactory();
        var overlay = new WindowsZonesOverlay(factory, ZonesOverlayOptions.Prototype);
        var snapshot = ZonesFixture.Snapshot(); var plan = ZonesFixture.Plan(snapshot);
        await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot));
        factory.Window.HideFailure = new IOException("synthetic");
        factory.Window.DisposeFailure = new IOException("synthetic");
        await overlay.DisposeAsync();
        Assert.Equal(VisualState.F, (await overlay.GetEffectiveStateAsync()).Data!.State);
        Assert.True(factory.Window.IsVisible);
        Assert.False((await overlay.InvalidateAsync(ZoneInvalidationReason.EnvironmentChanged)).Ok);
        Assert.Equal(VisualState.F, (await overlay.GetEffectiveStateAsync()).Data!.State);
        Assert.False((await overlay.HideZonesAsync()).Ok);
        factory.Window.HideFailure = null;
        factory.Window.DisposeFailure = null;
        await overlay.DisposeAsync();
        Assert.False(factory.Window.IsVisible);
        Assert.Equal(VisualState.N, (await overlay.GetEffectiveStateAsync()).Data!.State);
    }

    private sealed class MonitoredFactory : IZonesWindowFactory
    {
        public MonitoredWindow Window { get; } = new();
        public int Created { get; private set; }
        public IZonesWindow Create() { Created++; return Window; }
    }
    private sealed class MonitoredWindow : IZonesEnvironmentWindow
    {
        private Action? _changed;
        public int Subscribers { get; private set; }
        public int Disposals { get; private set; }
        public bool SignalDuringShow { get; set; }
        public bool IsVisible { get; private set; }
        public event Action? EnvironmentInvalidated
        {
            add { _changed += value; Subscribers++; }
            remove { _changed -= value; Subscribers--; }
        }
        public void Signal() => _changed?.Invoke();
        public void Show(IReadOnlyList<Zone> zones, DesktopGrid grid) { IsVisible = true; if (SignalDuringShow) Signal(); }
        public void Hide() => IsVisible = false;
        public void Dispose() { Disposals++; IsVisible = false; }
    }
}
