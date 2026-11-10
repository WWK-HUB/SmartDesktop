using System.Globalization;
using SmartDesktop.Contracts;
using static SmartDesktop.Planning.Tests.RuleBasedPlannerTests;

namespace SmartDesktop.Planning.Tests;

public class C04_ExtremeTests
{
    [Fact]
    public async Task Hundred_icons_and_full_grid_keep_all_targets_and_locks()
    {
        var items = Enumerable.Range(0, 100).Select(i => Item($"I{i:D3}", i % 10, i / 10, i >= 10)).ToArray();
        var s = Snapshot(10, 10, items);
        var a = items.Select(i => Assignment(i.ItemId)).ToArray();
        var t = Template(LayoutMode.Zones, new Region("cat", 0, 0, 10, 10));
        var p = await Plan(s, a, t);
        Assert.Equal(PlanStatus.Valid, p.Status);
        Assert.Equal(100, p.TargetCells.Length);
        foreach (var i in items.Where(i => !i.Movable)) Assert.Equal(i.CurrentCell, p.TargetCells.Single(x => x.ItemId == i.ItemId).Cell);
        Assert.Equal(p.Digest, (await Plan(s, a, t)).Digest);
    }
    [Fact]
    public async Task Seeded_random_inputs_are_complete_safe_and_permutation_invariant()
    {
        var random = new Random(20261110);
        for (var run = 0; run < 40; run++)
        {
            var cells = Enumerable.Range(0, 48).OrderBy(_ => random.Next()).Take(random.Next(1, 40)).ToArray();
            var items = cells.Select((c, i) => Item($"item-{i}", c % 8, c / 8, i % 4 != 0)).ToArray();
            var s = Snapshot(8, 6, items);
            var a = items.Where((_, i) => i % 5 != 0).Select(i => Assignment(i.ItemId)).ToArray();
            var t = Template(LayoutMode.Zones, new Region("cat", 0, 0, 8, 6));
            var p = await Plan(s, a, t);
            Assert.Equal(PlanStatus.Valid, p.Status);
            var q = await Plan(s with { Items = items.Reverse().ToArray() }, a.Reverse().ToArray(), t);
            Assert.Equal(p.Digest, q.Digest);
        }
    }
    [Fact]
    public async Task Culture_does_not_change_the_plan()
    {
        var s = Snapshot(5, 2, Item("i", 4, 1), Item("I", 3, 1));
        var a = s.Items.Select(i => Assignment(i.ItemId)).ToArray();
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            var p = await Plan(s, a, Template());
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal(p.Digest, (await Plan(s, a, Template())).Digest);
        }
        finally { CultureInfo.CurrentCulture = old; }
    }
    [Fact]
    public async Task Empty_snapshot_is_a_valid_empty_plan()
    {
        var p = await Plan(Snapshot(12, 8), [], Template());
        Assert.Equal(PlanStatus.Valid, p.Status);
        Assert.Empty(p.TargetCells);
    }
    [Fact]
    public async Task Excessive_automatic_search_blocks_and_explicit_regions_still_work()
    {
        var s = Snapshot(100, 100, Item("a", 99, 99));
        Assert.Equal(PlanStatus.Blocked, (await Plan(s, [Assignment("a")], Template())).Status);
        Assert.Equal(PlanStatus.Valid, (await Plan(s, [Assignment("a")], Template(LayoutMode.Native, new Region("cat", 0, 0, 1, 1)))).Status);
    }
}
