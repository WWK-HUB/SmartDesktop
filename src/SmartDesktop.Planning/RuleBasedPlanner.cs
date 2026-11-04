using SmartDesktop.Contracts;

namespace SmartDesktop.Planning;

/// <summary>C implements rules and deterministic layout here. Fixture planning lives in Mocks.</summary>
public sealed class RuleBasedPlanner : IPlanner
{
    public Task<Result<CategoryAssignment[]>> ClassifyAsync(DesktopSnapshot snapshot,
        CategoryAssignment[] overrides, ClassificationOptions options, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<CategoryAssignment[]>.Failure(ErrorCodes.NotImplemented, "C：规则分类尚待实现。"));
    public Task<Result<LayoutPlan>> CreatePlanAsync(DesktopSnapshot snapshot, CategoryAssignment[] assignments,
        LayoutTemplate template, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<LayoutPlan>.Failure(ErrorCodes.NotImplemented, "C：确定性布局尚待实现。"));
}
