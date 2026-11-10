using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.Planning.Tests;

public class RuleBasedPlannerTests
{
    internal static DesktopItem Item(string id, int col, int row, bool movable = true, ItemKind kind = ItemKind.File) =>
        new(id, id, kind, new Cell(col, row), new Point(col * 96, row * 96), "key-" + id, null, movable);
    internal static DesktopSnapshot Snapshot(int cols, int rows, params DesktopItem[] items)
    {
        var s = new DesktopSnapshot(2, Guid.NewGuid(), DateTimeOffset.UnixEpoch, items,
            new DesktopGrid(cols, rows, 96, 96, new Point(0, 0), new DisplayInfo(1, 1920, 1080, 96, 96, "synthetic", false, true), true), "", true, []);
        return Seal(s);
    }
    internal static DesktopSnapshot Seal(DesktopSnapshot s) => s with { Fingerprint = ContractJson.ComputeFingerprint(s) };
    internal static LayoutTemplate Template(LayoutMode mode = LayoutMode.Zones, params Region[] regions) =>
        new("test", "Test", mode, [], regions, [], 2);
    internal static CategoryAssignment Assignment(string id, string category = "cat", AssignmentSource source = AssignmentSource.Manual) =>
        new(id, category, source, "synthetic", true);
    internal static async Task<LayoutPlan> Plan(DesktopSnapshot s, CategoryAssignment[] a, LayoutTemplate t)
    {
        var r = await new RuleBasedPlanner().CreatePlanAsync(s, a, t);
        Assert.True(r.Ok);
        Assert.Equal(ContractJson.ComputePlanDigest(r.Data!), r.Data!.Digest);
        if (r.Data.Status == PlanStatus.Valid) Assert.True(PlanGuard.Validate(s, r.Data).Ok);
        else Assert.NotEmpty(r.Data.BlockingIssues);
        return r.Data;
    }
    [Theory]
    [InlineData(LayoutMode.Native)]
    [InlineData(LayoutMode.Zones)]
    public async Task Both_modes_plan_every_item_and_seal_digest(LayoutMode mode)
    {
        var s = Snapshot(4, 3, Item("a", 3, 2), Item("b", 2, 2));
        var p = await Plan(s, [Assignment("a"), Assignment("b")], Template(mode, new Region("cat", 0, 0, 2, 1)));
        Assert.Equal(PlanStatus.Valid, p.Status);
        Assert.Equal(new Cell(0, 0), p.TargetCells.Single(t => t.ItemId == "b").Cell);
        Assert.Equal(new Cell(1, 0), p.TargetCells.Single(t => t.ItemId == "a").Cell);
        Assert.Equal(mode == LayoutMode.Zones ? 1 : 0, p.Zones.Length);
    }
    [Fact]
    public async Task Missing_assignment_and_unsupported_are_reserved()
    {
        var s = Snapshot(4, 2, Item("unknown", 0, 0), Item("unsupported", 1, 0, kind: ItemKind.Unsupported), Item("move", 3, 1));
        var p = await Plan(s, [Assignment("unsupported"), Assignment("move")], Template(LayoutMode.Zones, new Region("cat", 0, 0, 3, 1)));
        Assert.Equal(PlanStatus.Valid, p.Status);
        Assert.Equal(new Cell(2, 0), p.TargetCells.Single(t => t.ItemId == "move").Cell);
        Assert.Equal(new Cell(0, 0), p.TargetCells.Single(t => t.ItemId == "unknown").Cell);
    }
    [Fact]
    public async Task Capacity_subtracts_other_fixed_occupants()
    {
        var s = Snapshot(4, 2, Item("unknown", 0, 0), Item("a", 2, 1), Item("b", 3, 1));
        var p = await Plan(s, [Assignment("a"), Assignment("b")], Template(LayoutMode.Native, new Region("cat", 0, 0, 2, 1)));
        Assert.Equal(PlanStatus.Blocked, p.Status);
        Assert.Contains("缺少 1", p.BlockingIssues[0]);
    }
    [Fact]
    public async Task Locked_member_outside_region_blocks()
    {
        var s = Snapshot(4, 3, Item("a", 3, 2));
        var t = Template(LayoutMode.Zones, new Region("cat", 0, 0, 2, 1)) with { LockedPersistentKeys = ["key-a"] };
        var p = await Plan(s, [Assignment("a")], t);
        Assert.Equal(PlanStatus.Blocked, p.Status);
        Assert.Contains("区域外", p.BlockingIssues[0]);
    }
    [Theory]
    [InlineData(0, 0, 0, 1)]
    [InlineData(0, 0, -1, 1)]
    [InlineData(int.MaxValue, 0, int.MaxValue, 1)]
    public async Task Invalid_and_overflowing_rectangles_block(int col, int row, int width, int height)
    {
        var p = await Plan(Snapshot(4, 4), [], Template(LayoutMode.Zones, new Region("cat", col, row, width, height)));
        Assert.Equal(PlanStatus.Blocked, p.Status);
    }
    [Fact]
    public async Task Overlapping_and_duplicate_regions_block()
    {
        foreach (var regions in new[] { new[] { new Region("a", 0, 0, 2, 2), new Region("b", 1, 1, 2, 2) },
            new[] { new Region("a", 0, 0, 1, 1), new Region("a", 2, 0, 1, 1) } })
            Assert.Equal(PlanStatus.Blocked, (await Plan(Snapshot(4, 4), [], Template(LayoutMode.Native, regions))).Status);
    }
    [Fact]
    public async Task Duplicate_assignments_and_stale_fingerprint_block_without_throwing()
    {
        var s = Snapshot(4, 4, Item("a", 0, 0));
        Assert.Equal(PlanStatus.Blocked, (await Plan(s, [Assignment("a"), Assignment("a")], Template())).Status);
        Assert.Equal(PlanStatus.Blocked, (await Plan(s with { Fingerprint = "stale" }, [], Template())).Status);
    }
    [Fact]
    public async Task Incomplete_source_blocks()
    {
        var s = Snapshot(4, 4, Item("a", 0, 0));
        foreach (var invalid in new[] { s with { CanWrite = false }, s with { Items = [s.Items[0] with { CurrentCell = null }] },
            s with { Items = [s.Items[0], Item("b", 0, 0)] }, s with { Grid = s.Grid with { Origin = null } } })
            Assert.Equal(PlanStatus.Blocked, (await Plan(Seal(invalid), [], Template())).Status);
    }
    [Fact]
    public async Task Automatic_regions_include_remaining_categories_and_have_stable_digest()
    {
        var s = Snapshot(8, 6, Item("a", 7, 5), Item("b", 1, 0), Item("c", 2, 0));
        var a = new[] { Assignment("a", "z"), Assignment("b", "a"), Assignment("c", "a") };
        var t = Template() with { CategoryOrder = ["z"] };
        var p = await Plan(s, a, t);
        var q = await Plan(s with { Items = s.Items.Reverse().ToArray() }, a.Reverse().ToArray(), t);
        Assert.Equal(PlanStatus.Valid, p.Status);
        Assert.Equal(new[] { "z", "a" }, p.Zones.Select(z => z.CategoryId));
        Assert.Equal(p.Digest, q.Digest);
        Assert.Equal(p.TargetCells, q.TargetCells);
    }
    [Fact]
    public async Task Frozen_fixture_stays_intact_but_production_uses_authorized_section_6_3_order()
    {
        var s = DemoFixture.Snapshot();
        var p = await Plan(s, DemoFixture.Assignments(), DemoFixture.Template());
        Assert.Equal(PlanStatus.Valid, p.Status);
        Assert.Equal(new Cell(1, 0), p.TargetCells.Single(t => t.ItemId == "I03").Cell);
        Assert.Equal(new Cell(2, 0), p.TargetCells.Single(t => t.ItemId == "I02").Cell);
        Assert.Equal("75bb4bad7ee7fd066ad25df22660847dab71102697891e75bdf42aa890ddb8a3", DemoFixture.Plan(s).Digest);
        Assert.Equal(new Cell(10, 5), p.TargetCells.Single(t => t.ItemId == "I08").Cell);
    }
}
