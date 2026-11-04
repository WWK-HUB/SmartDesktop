using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Planning;

namespace SmartDesktop.Planning.Tests;

public sealed class PlanningSeamTests
{
    [Fact]
    public async Task Production_placeholder_does_not_claim_algorithm_success()
    {
        var planner = new RuleBasedPlanner();
        Assert.Equal(ErrorCodes.NotImplemented, (await planner.ClassifyAsync(DemoFixture.Snapshot(), [], new(false, []))).Code);
        Assert.Equal(ErrorCodes.NotImplemented, (await planner.CreatePlanAsync(DemoFixture.Snapshot(), DemoFixture.Assignments(), DemoFixture.Template())).Code);
    }
}
