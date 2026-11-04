using SmartDesktop.Contracts;

namespace SmartDesktop.Mocks;

/// <summary>Synthetic 12x8 fixture only. Never use these keys or coordinates against Explorer.</summary>
public static class DemoFixture
{
    public static readonly DateTimeOffset Time = new(2026, 11, 4, 5, 0, 0, TimeSpan.Zero);
    public static DesktopSnapshot Snapshot()
    {
        var data = new (string Name, string Category, Cell Cell)[]
        {
            ("VS Code", "dev", new(2, 1)), ("Codex", "dev", new(4, 2)),
            ("Docker", "dev", new(7, 1)), ("Blender", "design", new(1, 5)),
            ("Aseprite", "design", new(3, 6)), ("Chrome", "office", new(9, 2)),
            ("WPS", "office", new(8, 6)), ("myweb", "project", new(10, 5))
        };
        var items = data.Select((x, i) => new DesktopItem($"I{i + 1:00}", x.Name,
            i == 7 ? ItemKind.Folder : ItemKind.Shortcut, x.Cell,
            new Point(x.Cell.Col * 96, x.Cell.Row * 106), $"demo:item:{i + 1:00}", null, true)).ToArray();
        var snapshot = new DesktopSnapshot(2, Guid.Parse("3b7dfbb1-5d5b-4d9b-a322-6b8fca3ec1aa"), Time,
            items, new DesktopGrid(12, 8, 96, 106, new Point(0, 0),
                new DisplayInfo(1, 1920, 1080, 96, 96, "demo-session", false, true), true),
            "", true, ["仅合成演示数据，未读取真实桌面。"]);
        return snapshot with { Fingerprint = ContractJson.ComputeFingerprint(snapshot) };
    }

    public static LayoutTemplate Template(LayoutMode mode = LayoutMode.Native) => new("demo-left-blocks",
        "演示：从左到右分类块", mode, ["dev", "design", "office", "project"],
        [new("dev", 0, 0, 3, 2), new("design", 4, 0, 3, 2),
         new("office", 8, 0, 3, 2), new("project", 9, 4, 3, 2)], ["demo:item:08"], 2);

    public static CategoryAssignment[] Assignments() => Enumerable.Range(1, 8).Select(i =>
        new CategoryAssignment($"I{i:00}", i <= 3 ? "dev" : i <= 5 ? "design" : i <= 7 ? "office" : "project",
            AssignmentSource.BuiltinRule, "固定夹具类别；不是已实现的分类引擎。", true)).ToArray();

    public static LayoutPlan Plan(DesktopSnapshot source, LayoutMode mode = LayoutMode.Native)
    {
        Cell[] targets = [new(0, 0), new(1, 0), new(2, 0), new(4, 0), new(5, 0), new(8, 0), new(9, 0), new(10, 5)];
        var zones = mode == LayoutMode.Native ? [] : Template(mode).Regions.Select((r, i) =>
            new Zone($"Z{i + 1}", r.CategoryId, r.CategoryId, r.Col, r.Row, r.Width, r.Height, true)).ToArray();
        return ContractJson.Seal(new LayoutPlan(Guid.NewGuid(), source.SnapshotId, source.Fingerprint, mode,
            targets.Select((c, i) => new TargetCell($"I{i + 1:00}", c)).ToArray(), zones,
            PlanStatus.Valid, [], ["固定夹具计划，不代表 C 模块算法已实现。"], "", ["demo:item:08"]));
    }
}
