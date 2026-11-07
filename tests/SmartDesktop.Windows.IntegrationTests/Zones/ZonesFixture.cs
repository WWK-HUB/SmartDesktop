using SmartDesktop.Contracts;

namespace SmartDesktop.Windows.IntegrationTests.Zones;

/// <summary>
/// D: self-contained synthetic state for the Zones prototype. No Shell scan, no real desktop data,
/// and the fixture never claims to be Windows evidence (see docs/testing/G1-G3.md).
/// </summary>
internal static class ZonesFixture
{
    public static DesktopSnapshot Snapshot()
    {
        var items = new[]
        {
            new DesktopItem("I01", "VS Code", ItemKind.Shortcut, new Cell(0, 0), new Point(0, 0),
                "test:item:01", null, true),
            new DesktopItem("I02", "Chrome", ItemKind.Shortcut, new Cell(1, 0), new Point(96, 0),
                "test:item:02", null, true),
            new DesktopItem("I03", "Notes", ItemKind.Folder, new Cell(2, 1), new Point(192, 106),
                "test:item:03", null, true)
        };
        var grid = new DesktopGrid(12, 8, 96, 106, new Point(0, 0),
            new DisplayInfo(1, 1920, 1080, 96, 96, "test-session", false, true), true);
        var snapshot = new DesktopSnapshot(ContractVersion.Schema, Guid.NewGuid(), DateTimeOffset.UnixEpoch,
            items, grid, "", true, ["合成测试状态，不读取真实桌面。"]);
        return snapshot with { Fingerprint = ContractJson.ComputeFingerprint(snapshot) };
    }

    public static LayoutPlan Plan(DesktopSnapshot snapshot, LayoutMode mode = LayoutMode.Zones)
    {
        Zone[] zones = mode == LayoutMode.Zones
            ?
            [
                new Zone("Z1", "dev", "dev", 0, 0, 3, 2, true),
                new Zone("Z2", "office", "office", 4, 0, 3, 2, true)
            ]
            : [];
        return ContractJson.Seal(new LayoutPlan(Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint, mode,
            [.. snapshot.Items.Select(i => new TargetCell(i.ItemId, i.CurrentCell!))], zones,
            PlanStatus.Valid, [], [], "", []));
    }

    public static VerifiedActualState State(LayoutPlan plan, DesktopSnapshot snapshot,
        ExecutionStatus status = ExecutionStatus.Ok, string? actualFingerprint = null)
    {
        var items = plan.TargetCells.Select(t => new ItemExecutionResult(t.ItemId, t.Cell, t.Cell,
            ExecutionStatus.Ok, null)).ToArray();
        var execution = new ExecutionResult(plan.PlanId, status, items, Guid.NewGuid().ToString("N"),
            actualFingerprint ?? snapshot.Fingerprint);
        return new VerifiedActualState(snapshot, execution);
    }
}
