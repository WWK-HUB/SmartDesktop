using SmartDesktop.Contracts;
using SmartDesktop.Zones;

namespace SmartDesktop.Windows.IntegrationTests.Zones;

public sealed class ZonesReviewRegressionTests
{
    [Fact]
    public async Task Failed_hide_and_disposal_must_not_claim_the_visible_window_is_hidden()
    {
        var snapshot = ZonesFixture.Snapshot();
        var plan = ZonesFixture.Plan(snapshot);
        var factory = new FakeZonesWindowFactory();
        await using var overlay = new WindowsZonesOverlay(factory, ZonesOverlayOptions.Prototype);
        Assert.True((await overlay.ShowZonesAsync(plan, ZonesFixture.State(plan, snapshot))).Ok);
        factory.Window.HideFailure = new InvalidOperationException("cannot hide");
        factory.Window.DisposeFailure = new InvalidOperationException("cannot close");
        Assert.False((await overlay.HideZonesAsync()).Ok);
        Assert.Equal(VisualState.F, overlay.State);
        Assert.True(factory.Window.IsVisible);
        factory.Window.HideFailure = null;
        factory.Window.DisposeFailure = null;
        Assert.True((await overlay.HideZonesAsync()).Ok);
    }

    [Theory]
    [InlineData("digest")]
    [InlineData("planId")]
    [InlineData("missingTarget")]
    [InlineData("missingReadback")]
    [InlineData("failedReadback")]
    [InlineData("overlap")]
    [InlineData("grid")]
    public async Task Unverified_layouts_never_create_a_window(string fault)
    {
        var s = ZonesFixture.Snapshot();
        var p = ZonesFixture.Plan(s);
        var actual = ZonesFixture.State(p, s);
        switch (fault)
        {
            case "digest": p = p with { Digest = "wrong" }; break;
            case "planId": actual = actual with { Execution = actual.Execution with { PlanId = Guid.NewGuid() } }; break;
            case "missingTarget": p = ContractJson.Seal(p with { TargetCells = p.TargetCells[..^1] }); break;
            case "missingReadback": actual = actual with { Execution = actual.Execution with { ItemResults = [] } }; break;
            case "failedReadback": actual = actual with { Execution = actual.Execution with { ItemResults = actual.Execution.ItemResults.Select(i => i with { Status = ExecutionStatus.Failed }).ToArray() } }; break;
            case "overlap": p = ContractJson.Seal(p with { Zones = [p.Zones[0], p.Zones[1] with { Col = 0 }] }); break;
            case "grid":
                s = s with { CanWrite = false };
                s = s with { Fingerprint = ContractJson.ComputeFingerprint(s) };
                actual = ZonesFixture.State(p, s); break;
        }
        var factory = new FakeZonesWindowFactory();
        await using var overlay = new WindowsZonesOverlay(factory, ZonesOverlayOptions.Prototype);
        Assert.False((await overlay.ShowZonesAsync(p, actual)).Ok);
        Assert.Equal(0, factory.CreateCalls);
        Assert.Equal(VisualState.F, overlay.State);
    }
}
