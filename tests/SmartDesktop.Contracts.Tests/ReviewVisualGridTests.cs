using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.Contracts.Tests;

public sealed class ReviewVisualGridTests
{
    [Theory]
    [InlineData("origin")]
    [InlineData("spacing")]
    [InlineData("dimensions")]
    public void Effective_visual_state_requires_a_usable_grid(string fault)
    {
        var s = DemoFixture.Snapshot();
        var p = DemoFixture.Plan(s, LayoutMode.Zones);
        s = s with { Items = s.Items.Select(i => i with { CurrentCell = p.TargetCells.Single(t => t.ItemId == i.ItemId).Cell }).ToArray() };
        var grid = fault switch
        {
            "origin" => s.Grid with { Origin = null },
            "spacing" => s.Grid with { SpacingX = 0 },
            _ => s.Grid with { Columns = 0 }
        };
        s = s with { Grid = grid };
        s = s with { Fingerprint = ContractJson.ComputeFingerprint(s) };
        var execution = new ExecutionResult(p.PlanId, ExecutionStatus.Ok, p.TargetCells.Select(t =>
            new ItemExecutionResult(t.ItemId, t.Cell, t.Cell, ExecutionStatus.Ok, null)).ToArray(), Guid.NewGuid().ToString("N"), s.Fingerprint);
        Assert.False(EffectiveZonesGuard.Validate(p, new VerifiedActualState(s, execution)).Ok);
    }
}
