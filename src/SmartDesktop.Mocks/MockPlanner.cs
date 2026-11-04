using SmartDesktop.Contracts;

namespace SmartDesktop.Mocks;

/// <summary>Fixture responses only. Not the production rule/layout algorithm.</summary>
public sealed class MockPlanner : IPlanner
{
    public bool BlockPlan { get; set; }
    public Task<Result<CategoryAssignment[]>> ClassifyAsync(DesktopSnapshot snapshot,
        CategoryAssignment[] overrides, ClassificationOptions options, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (options.AiEnabled || overrides.Length > 0 || !KnownItems(snapshot))
            return Task.FromResult(Result<CategoryAssignment[]>.Failure(ErrorCodes.NotImplemented,
                "Mock 只提供固定夹具分类；人工编辑和 AI 由 C/A 实现。"));
        return Task.FromResult(Result<CategoryAssignment[]>.Success(DemoFixture.Assignments()));
    }

    public Task<Result<LayoutPlan>> CreatePlanAsync(DesktopSnapshot snapshot,
        CategoryAssignment[] assignments, LayoutTemplate template, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!KnownItems(snapshot) || template.TemplateId != "demo-left-blocks")
            return Task.FromResult(Result<LayoutPlan>.Failure(ErrorCodes.NotImplemented, "Mock 仅支持演示模板和图标集。"));
        var plan = DemoFixture.Plan(snapshot, template.Mode);
        if (BlockPlan) plan = plan with { Status = PlanStatus.Blocked, BlockingIssues = ["模拟区域容量不足。"] };
        return Task.FromResult(Result<LayoutPlan>.Success(plan));
    }
    private static bool KnownItems(DesktopSnapshot snapshot) => snapshot.Items.Select(i => i.ItemId)
        .Order(StringComparer.Ordinal).SequenceEqual(DemoFixture.Snapshot().Items.Select(i => i.ItemId).Order(StringComparer.Ordinal));
}
