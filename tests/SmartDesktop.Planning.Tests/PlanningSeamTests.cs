using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.Planning.Tests;

public sealed class PlanningSeamTests
{
    [Fact]
    public async Task Production_plan_passes_the_shared_write_boundary_guard()
    {
        var planner = new RuleBasedPlanner();
        var snapshot = DemoFixture.Snapshot();
        var classified = await planner.ClassifyAsync(snapshot, [], new(false, []));
        Assert.True(classified.Ok);
        Assert.Equal(new[] { "dev", "dev", "dev", "design", "design", "office", "office", "project" }, classified.Data!.Select(a => a.CategoryId));
        var planned = await planner.CreatePlanAsync(snapshot, classified.Data!, DemoFixture.Template());
        Assert.True(planned.Ok);
        Assert.True(PlanGuard.Validate(snapshot, planned.Data!).Ok);
    }
}
