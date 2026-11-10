using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.Contracts.Tests;

public sealed class EffectiveZonesContractTests
{
    private static async Task<(MockShellAdapter Shell, LayoutPlan Plan, VerifiedActualState Actual)> Verified()
    {
        var store = new MockStore();
        var shell = new MockShellAdapter(store);
        var source = (await shell.ScanDesktopAsync()).Data!;
        var plan = DemoFixture.Plan(source, LayoutMode.Zones);
        var backup = (await store.SaveSnapshotAsync(source, SnapshotKind.PreArrange)).Data!;
        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, plan.PlanId, source.SnapshotId, plan.Digest, DateTimeOffset.UtcNow, false);
        var result = (await shell.ExecutePlanAsync(plan, source, backup, approval)).Data!;
        return (shell, plan, new((await shell.ScanDesktopAsync()).Data!, result));
    }

    [Fact]
    public async Task Pure_visual_show_hide_reuses_only_matching_confirmed_state_and_never_writes_icons()
    {
        var (shell, plan, actual) = await Verified();
        var overlay = new MockTrackedZones();
        var writes = shell.WriteCalls;
        Assert.True(EffectiveZonesGuard.Validate(plan, actual).Ok);
        Assert.True((await overlay.ShowZonesAsync(plan, actual)).Ok);
        var state = (await overlay.GetEffectiveStateAsync()).Data!;
        Assert.Equal(VisualState.Z, state.State);
        Assert.True(EffectiveZonesGuard.Validate(state, actual.Snapshot).Ok);
        await overlay.HideZonesAsync();
        Assert.True(EffectiveZonesGuard.Validate((await overlay.GetEffectiveStateAsync()).Data!, actual.Snapshot).Ok);
        shell.SimulateExternalChange();
        Assert.False(EffectiveZonesGuard.Validate(state, (await shell.ScanDesktopAsync()).Data!).Ok);
        await overlay.InvalidateAsync(ZoneInvalidationReason.EnvironmentChanged);
        Assert.Null((await overlay.GetEffectiveStateAsync()).Data!.ConfirmedPlan);
        Assert.Equal(writes, shell.WriteCalls);
    }
    [Fact]
    public async Task Invalid_digest_partial_execution_and_inconsistent_actual_are_rejected_hidden()
    {
        var (_, plan, actual) = await Verified();
        var overlay = new MockTrackedZones();
        Assert.False((await overlay.ShowZonesAsync(plan with { Digest = "forged" }, actual)).Ok);
        Assert.False((await overlay.ShowZonesAsync(plan, actual with { Execution = actual.Execution with { Status = ExecutionStatus.Partial } })).Ok);
        Assert.False((await overlay.ShowZonesAsync(plan, actual with { Execution = actual.Execution with { ItemResults = [] } })).Ok);
        Assert.False((await overlay.ShowZonesAsync(plan, actual with { Snapshot = actual.Snapshot with { Fingerprint = "changed" } })).Ok);
        var overlapping = ContractJson.Seal(plan with { Zones = [plan.Zones[0], plan.Zones[0] with { ZoneId = "other" }] });
        Assert.False((await overlay.ShowZonesAsync(overlapping, actual)).Ok);
        Assert.Equal(VisualState.F, (await overlay.GetEffectiveStateAsync()).Data!.State);
        Assert.Null((await overlay.GetEffectiveStateAsync()).Data!.ConfirmedPlan);
    }
    [Fact]
    public async Task Visual_failure_and_dispose_clear_effective_layout_without_changing_execution()
    {
        var (_, plan, actual) = await Verified();
        var overlay = new MockTrackedZones { FailShow = true };
        Assert.False((await overlay.ShowZonesAsync(plan, actual)).Ok);
        Assert.Equal(ExecutionStatus.Ok, actual.Execution.Status);
        overlay.FailShow = false;
        Assert.True((await overlay.ShowZonesAsync(plan, actual)).Ok);
        await overlay.DisposeAsync();
        var state = (await overlay.GetEffectiveStateAsync()).Data!;
        Assert.Equal(VisualState.N, state.State);
        Assert.Null(state.ConfirmedPlan);
        Assert.False((await overlay.ShowZonesAsync(plan, actual)).Ok);
    }
}
