using SmartDesktop.Contracts;
using static SmartDesktop.Planning.Tests.RuleBasedPlannerTests;

namespace SmartDesktop.Planning.Tests;

public sealed class C05_PersistenceAndRulesTests
{
    private static readonly Guid FirstRule = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid SecondRule = Guid.Parse("00000000-0000-0000-0000-000000000002");

    [Fact]
    public async Task Reloaded_rules_use_priority_id_ties_and_enabled_state()
    {
        var planner = new RuleBasedPlanner();
        var snapshot = Snapshot(4, 4, Item("Photo Editor", 0, 0) with { Metadata = new(".jpg") });
        var rules = new UserRuleSet(1, [
            new(SecondRule, "second", RuleMatchKind.Keyword, "PHOTO", 10, true),
            new(FirstRule, "first", RuleMatchKind.ExactName, "photo editor", 10, true),
            new(Guid.NewGuid(), "lower", RuleMatchKind.Extension, ".jpg", 20, true),
            new(Guid.NewGuid(), "disabled", RuleMatchKind.Extension, ".jpg", 0, false)
        ]);
        var reloaded = ContractJson.Clone(rules with { Rules = rules.Rules.Reverse().ToArray() });
        foreach (var source in new[] { rules, reloaded })
        {
            var result = await planner.ClassifyWithPreferencesAsync(snapshot, new(1, []), source);
            var category = Assert.Single(result.Data!.Assignments);
            Assert.Equal("first", category.CategoryId);
            Assert.Contains(FirstRule.ToString("N"), category.Reason);
        }
    }

    [Fact]
    public async Task Manual_override_follows_unique_identity_across_snapshot_ids_and_local_item_ids()
    {
        var planner = new RuleBasedPlanner();
        var item = Item("a", 0, 0) with { DisplayName = "Photos" };
        var other = Item("b", 1, 0) with { DisplayName = item.DisplayName };
        var overrides = ContractJson.Clone(new ManualOverrideSet(1, [new(Guid.NewGuid(), item.PersistentKey!, item.Kind, "manual", true)]));
        var rules = new UserRuleSet(1, [new(FirstRule, "photos", RuleMatchKind.ExactName, "Photos", 1, true)]);
        var result = await planner.ClassifyWithPreferencesAsync(Snapshot(4, 4, item with { ItemId = "new" }, other), overrides, rules);
        Assert.Equal("manual", result.Data!.Assignments.Single(a => a.ItemId == "new").CategoryId);
        Assert.Equal("photos", result.Data.Assignments.Single(a => a.ItemId == "b").CategoryId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Ambiguous_identity_or_type_change_is_reported_without_applying_override(bool duplicate)
    {
        var item = Item("a", 0, 0);
        var other = Item("b", 1, 0) with { PersistentKey = duplicate ? item.PersistentKey : "other" };
        var snapshot = Snapshot(4, 4, item, other);
        var record = new ManualCategoryOverride(Guid.NewGuid(), item.PersistentKey!,
            duplicate ? item.Kind : ItemKind.Folder, "manual", true);
        var result = await new RuleBasedPlanner().ClassifyWithPreferencesAsync(snapshot, new(1, [record]), new(1, []));
        Assert.Equal(record.OverrideId, Assert.Single(result.Data!.Rejected).OverrideId);
        Assert.All(result.Data.Assignments, a => Assert.NotEqual(AssignmentSource.Manual, a.Source));
    }
}
