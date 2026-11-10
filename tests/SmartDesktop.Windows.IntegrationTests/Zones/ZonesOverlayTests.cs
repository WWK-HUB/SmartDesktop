using SmartDesktop.Contracts;
using SmartDesktop.Zones;

namespace SmartDesktop.Windows.IntegrationTests.Zones;

/// <summary>
/// D-03 automated checks. These drive the real state machine with a recording window; they are not
/// Windows G3 evidence. G3-01/02/03 still require a recorded manual run on a test account or VM.
/// </summary>
public sealed class ZonesOverlayTests
{
    [Fact]
    public async Task Show_paints_a_valid_zones_plan()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ZonesFixture.Plan(snapshot);
        var (overlay, factory) = Create();

        var result = await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot));

        Assert.True(result.Ok, result.Message);
        Assert.Equal(VisualState.Z, result.Data);
        Assert.Equal(VisualState.Z, overlay.State);
        Assert.True(factory.Window.IsVisible);
        Assert.Equal(2, factory.Window.LastZones.Length);
    }

    [Fact]
    public async Task Repeated_show_reuses_a_single_window()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ZonesFixture.Plan(snapshot);
        var state = ZonesFixture.State(plan, snapshot);
        var (overlay, factory) = Create();

        await overlay.ShowZonesAsync(plan, state);
        var second = await overlay.ShowZonesAsync(plan, state);

        Assert.True(second.Ok);
        Assert.Equal(1, factory.CreateCalls);
        Assert.Equal(2, factory.Window.ShowCalls);
        Assert.True(factory.Window.IsVisible);
        Assert.Equal(VisualState.Z, overlay.State);
    }

    [Fact]
    public async Task Hide_is_idempotent()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ZonesFixture.Plan(snapshot);
        var (overlay, factory) = Create();
        await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot));

        var first = await overlay.HideZonesAsync();
        var second = await overlay.HideZonesAsync();

        Assert.True(first.Ok);
        Assert.True(second.Ok);
        Assert.Equal(VisualState.N, first.Data);
        Assert.Equal(VisualState.N, second.Data);
        Assert.False(factory.Window.IsVisible);
        Assert.Equal(VisualState.N, overlay.State);
    }

    [Fact]
    public async Task Show_rejects_a_native_plan_and_hides_the_previous_layer()
    {
        var snapshot = ZonesFixture.Snapshot();
        var zonesPlan = ZonesFixture.Plan(snapshot);
        var nativePlan = ZonesFixture.Plan(snapshot, LayoutMode.Native);
        var (overlay, factory) = Create();
        await overlay.ShowZonesAsync(zonesPlan, ZonesFixture.State(zonesPlan, snapshot));

        var result = await overlay.ShowZonesAsync(nativePlan, ZonesFixture.State(nativePlan, snapshot));

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ZonesUnavailable, result.Code);
        Assert.False(factory.Window.IsVisible);
        Assert.Equal(VisualState.F, overlay.State);
    }

    [Fact]
    public async Task Show_rejects_a_partial_execution()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ZonesFixture.Plan(snapshot);
        var (overlay, factory) = Create();

        var result = await overlay.ShowZonesAsync(plan,
            ZonesFixture.State(plan, snapshot, ExecutionStatus.Partial));

        Assert.False(result.Ok);
        Assert.Equal(0, factory.CreateCalls);
        Assert.Equal(VisualState.F, overlay.State);
    }

    [Fact]
    public async Task Show_rejects_a_stale_actual_fingerprint()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ZonesFixture.Plan(snapshot);
        var (overlay, factory) = Create();

        var result = await overlay.ShowZonesAsync(plan,
            ZonesFixture.State(plan, snapshot, actualFingerprint: "stale"));

        Assert.False(result.Ok);
        Assert.Equal(0, factory.CreateCalls);
    }

    [Fact]
    public async Task Show_rejects_an_icon_that_moved_after_planning()
    {
        var planned = ZonesFixture.Snapshot();
        var plan = ZonesFixture.Plan(planned);
        var moved = planned with
        {
            Items = [.. planned.Items.Select(i => i.ItemId == "I01"
                ? i with { CurrentCell = new Cell(5, 5), ViewPoint = new Point(480, 530) }
                : i)]
        };
        moved = moved with { Fingerprint = ContractJson.ComputeFingerprint(moved) };
        var (overlay, factory) = Create();

        var result = await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, moved));

        Assert.False(result.Ok);
        Assert.Equal(0, factory.CreateCalls);
        Assert.Contains("位置", result.Message);
    }

    [Fact]
    public async Task Show_hides_when_the_window_throws()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ZonesFixture.Plan(snapshot);
        var (overlay, factory) = Create();
        factory.Window.ShowFailure = new InvalidOperationException("boom");

        var result = await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot));

        Assert.False(result.Ok);
        Assert.False(factory.Window.IsVisible);
        Assert.Equal(VisualState.F, overlay.State);
        Assert.Contains("boom", overlay.LastError);
    }

    [Fact]
    public async Task Dispose_is_idempotent_and_releases_the_window()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ZonesFixture.Plan(snapshot);
        var (overlay, factory) = Create();
        await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot));

        await overlay.DisposeAsync();
        await overlay.DisposeAsync();

        Assert.Equal(1, factory.Window.DisposeCalls);
        Assert.False(factory.Window.IsVisible);
        Assert.Equal(VisualState.N, overlay.State);
        var afterDispose = await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot));
        Assert.False(afterDispose.Ok);
    }

    [Fact]
    public async Task Hundred_show_hide_cycles_keep_one_window_and_end_hidden()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ZonesFixture.Plan(snapshot);
        var state = ZonesFixture.State(plan, snapshot);
        var (overlay, factory) = Create();

        for (var i = 0; i < 100; i++)
        {
            Assert.True((await overlay.ShowZonesAsync(plan, state)).Ok);
            Assert.True((await overlay.HideZonesAsync()).Ok);
        }

        Assert.Equal(1, factory.CreateCalls);
        Assert.Equal(100, factory.Window.ShowCalls);
        Assert.Equal(100, factory.Window.HideCalls);
        Assert.False(factory.Window.IsVisible);
        Assert.Equal(VisualState.N, overlay.State);
    }

    [Fact]
    public async Task Disabled_overlay_refuses_to_show()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ZonesFixture.Plan(snapshot);
        var factory = new FakeZonesWindowFactory();
        await using var overlay = new WindowsZonesOverlay(factory, ZonesOverlayOptions.Disabled);

        var result = await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot));

        Assert.False(result.Ok);
        Assert.Equal(0, factory.CreateCalls);
        Assert.Equal(VisualState.F, overlay.State);
        Assert.Contains("G3", result.Message);
    }

    [Fact]
    public async Task Show_rejects_a_plan_without_zones()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ContractJson.Seal(ZonesFixture.Plan(snapshot) with { Zones = [] });
        var (overlay, _) = Create();

        var result = await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot));

        Assert.False(result.Ok);
        Assert.Contains("分区", result.Message);
    }

    [Fact]
    public async Task Show_rejects_a_zone_outside_the_grid()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ContractJson.Seal(ZonesFixture.Plan(snapshot) with
        {
            Zones = [new Zone("Z1", "dev", "dev", 11, 0, 3, 2, true)]
        });
        var (overlay, _) = Create();

        var result = await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot));

        Assert.False(result.Ok);
        Assert.Contains("越界", result.Message);
    }

    [Fact]
    public async Task Show_rejects_a_blocked_plan()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ContractJson.Seal(ZonesFixture.Plan(snapshot) with
        {
            Status = PlanStatus.Blocked,
            BlockingIssues = ["容量不足"]
        });
        var (overlay, _) = Create();

        var result = await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot));

        Assert.False(result.Ok);
        Assert.Contains("阻断", result.Message);
    }

    [Fact]
    public async Task Show_rejects_duplicate_zone_identities()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ContractJson.Seal(ZonesFixture.Plan(snapshot) with
        {
            Zones =
            [
                new Zone("Z1", "dev", "dev", 0, 0, 3, 2, true),
                new Zone("Z1", "office", "office", 4, 0, 3, 2, true)
            ]
        });
        var (overlay, _) = Create();

        var result = await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot));

        Assert.False(result.Ok);
        Assert.Contains("重复", result.Message);
    }

    private static (WindowsZonesOverlay Overlay, FakeZonesWindowFactory Factory) Create()
    {
        var factory = new FakeZonesWindowFactory();
        return (new WindowsZonesOverlay(factory, ZonesOverlayOptions.Prototype), factory);
    }
}
