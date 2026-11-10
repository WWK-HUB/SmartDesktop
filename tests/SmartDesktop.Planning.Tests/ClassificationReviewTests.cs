using SmartDesktop.Contracts;
using static SmartDesktop.Planning.Tests.RuleBasedPlannerTests;

namespace SmartDesktop.Planning.Tests;

public sealed class ClassificationReviewTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Supplied_ai_cannot_override_builtin_or_manual(bool ai)
    {
        var s = Snapshot(4, 4, Item("Codex", 0, 0), Item("unknown", 1, 0));
        var planner = new RuleBasedPlanner();
        var result = await planner.ClassifyAsync(s,
            [Assignment("Codex", "from-ai", AssignmentSource.Ai), Assignment("unknown", "manual")], new(ai, []));
        Assert.True(result.Ok);
        Assert.Equal("dev", result.Data!.Single(a => a.ItemId == "Codex").CategoryId);
        Assert.Equal(AssignmentSource.Manual, result.Data!.Single(a => a.ItemId == "unknown").Source);
    }
    [Fact]
    public async Task User_rule_wins_over_builtin_and_ai_and_manual_wins_over_user_rule()
    {
        var s = Snapshot(4, 4, Item("Codex", 0, 0));
        var planner = new RuleBasedPlanner();
        var options = new ClassificationOptions(true, [new("user", "Codex", false)]);
        var user = await planner.ClassifyAsync(s, [Assignment("Codex", "ai", AssignmentSource.Ai)], options);
        Assert.Equal(AssignmentSource.UserRule, Assert.Single(user.Data!).Source);
        var manual = await planner.ClassifyAsync(s, [Assignment("Codex", "manual")], options);
        Assert.Equal(AssignmentSource.Manual, Assert.Single(manual.Data!).Source);
    }
    [Fact]
    public async Task Unsupported_items_are_not_guessed_and_ai_remains_unconfirmed()
    {
        var s = Snapshot(4, 4, Item("Codex", 0, 0, kind: ItemKind.Unsupported), Item("unknown", 1, 0));
        var r = await new RuleBasedPlanner().ClassifyAsync(s, [Assignment("unknown", "ai", AssignmentSource.Ai)], new(true, []));
        Assert.Equal(AssignmentSource.Unclassified, r.Data!.Single(a => a.ItemId == "Codex").Source);
        Assert.False(r.Data!.Single(a => a.ItemId == "unknown").Confirmed);
    }
    [Fact]
    public async Task Duplicate_manual_overrides_fail_instead_of_using_first_array_entry()
    {
        var s = Snapshot(4, 4, Item("a", 0, 0));
        Assert.False((await new RuleBasedPlanner().ClassifyAsync(s, [Assignment("a"), Assignment("a", "other")], new(false, []))).Ok);
    }
    [Fact]
    public async Task Cancellation_is_honored_before_any_planning()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new RuleBasedPlanner().CreatePlanAsync(Snapshot(4, 4), [], Template(), cancel.Token));
    }
    [Fact]
    public async Task Automatic_hundred_icon_search_is_bounded_and_produces_a_valid_plan()
    {
        var items = Enumerable.Range(0, 100).Select(i => Item($"I{i}", i % 20, i / 20)).ToArray();
        var s = Snapshot(20, 20, items);
        var started = System.Diagnostics.Stopwatch.StartNew();
        var p = await Plan(s, items.Select(i => Assignment(i.ItemId)).ToArray(), Template());
        Assert.Equal(PlanStatus.Valid, p.Status);
        Assert.Equal(100, p.TargetCells.Length);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(10), $"100 icon search took {started.Elapsed}");
    }
}
