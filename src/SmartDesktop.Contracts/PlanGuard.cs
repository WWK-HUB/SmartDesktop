namespace SmartDesktop.Contracts;

// Shared validation, not C's layout algorithm. B must validate again before any real write.
public static class PlanGuard
{
    public static Result<Unit> Validate(DesktopSnapshot source, LayoutPlan plan)
    {
        if (!source.CanWrite || source.SchemaVersion != ContractVersion.Schema)
            return Fail(ErrorCodes.ScanIncomplete, "扫描不完整或版本不支持。");
        if (!source.Grid.Calibrated || source.Grid.Origin is null || source.Grid.Columns <= 0 ||
            source.Grid.Rows <= 0 || source.Grid.SpacingX <= 0 || source.Grid.SpacingY <= 0)
            return Fail(ErrorCodes.GridUncalibrated, "网格尚未校准。");
        if (source.Grid.Display.AutoArrange || !source.Grid.Display.IconsVisible)
            return Fail(ErrorCodes.AutoArrangeEnabled, "自动排列开启或桌面图标已隐藏。");
        if (source.Grid.Display.MonitorCount != 1)
            return Fail(ErrorCodes.PlanBlocked, "基线仅支持单显示器。");
        if (plan.SourceSnapshotId != source.SnapshotId || plan.SourceFingerprint != source.Fingerprint ||
            source.Fingerprint != ContractJson.ComputeFingerprint(source))
            return Fail(ErrorCodes.PlanStale, "源快照或指纹不匹配。");
        if (plan.Digest != ContractJson.ComputePlanDigest(plan))
            return Fail(ErrorCodes.ApprovalInvalid, "计划摘要不匹配。");
        if (plan.Status != PlanStatus.Valid || plan.BlockingIssues.Length > 0)
            return Fail(ErrorCodes.PlanBlocked, "方案被阻断。");
        if (source.Items.Select(i => i.ItemId).Distinct(StringComparer.Ordinal).Count() != source.Items.Length ||
            source.Items.Any(i => i.CurrentCell is null || !Inside(i.CurrentCell, source.Grid)) ||
            source.Items.Select(i => i.CurrentCell).Distinct().Count() != source.Items.Length)
            return Fail(ErrorCodes.ScanIncomplete, "源图标身份或占位无效。");
        if (plan.TargetCells.Length != source.Items.Length ||
            plan.TargetCells.Select(t => t.ItemId).Distinct(StringComparer.Ordinal).Count() != source.Items.Length ||
            !plan.TargetCells.Select(t => t.ItemId).Order(StringComparer.Ordinal)
                .SequenceEqual(source.Items.Select(i => i.ItemId).Order(StringComparer.Ordinal)) ||
            plan.TargetCells.Select(t => t.Cell).Distinct().Count() != plan.TargetCells.Length ||
            plan.TargetCells.Any(t => !Inside(t.Cell, source.Grid)))
            return Fail(ErrorCodes.PlanBlocked, "目标缺失、重叠或越界。");
        foreach (var item in source.Items)
        {
            var target = plan.TargetCells.Single(t => t.ItemId == item.ItemId);
            if ((!item.Movable || item.Kind == ItemKind.Unsupported ||
                (item.PersistentKey is not null && plan.LockedPersistentKeys.Contains(item.PersistentKey))) &&
                target.Cell != item.CurrentCell)
                return Fail(ErrorCodes.PlanBlocked, "固定图标发生移动。");
        }
        var zones = plan.Zones;
        if (zones.Select(z => z.ZoneId).Distinct(StringComparer.Ordinal).Count() != zones.Length ||
            zones.Any(z => z.Width <= 0 || z.Height <= 0 || z.Col < 0 || z.Row < 0 ||
                (long)z.Col + z.Width > source.Grid.Columns || (long)z.Row + z.Height > source.Grid.Rows))
            return Fail(ErrorCodes.PlanBlocked, "分区越界或无效。");
        for (var a = 0; a < zones.Length; a++)
            for (var b = a + 1; b < zones.Length; b++)
                if (zones[a].Col < zones[b].Col + zones[b].Width && zones[b].Col < zones[a].Col + zones[a].Width &&
                    zones[a].Row < zones[b].Row + zones[b].Height && zones[b].Row < zones[a].Row + zones[a].Height)
                    return Fail(ErrorCodes.PlanBlocked, "分区重叠。");
        return Result<Unit>.Success(new Unit());
    }

    public static bool SameState(DesktopSnapshot expected, DesktopSnapshot current) =>
        expected.SnapshotId == current.SnapshotId && expected.Fingerprint == current.Fingerprint &&
        current.Fingerprint == ContractJson.ComputeFingerprint(current);

    private static bool Inside(Cell cell, DesktopGrid grid) =>
        cell.Col >= 0 && cell.Row >= 0 && cell.Col < grid.Columns && cell.Row < grid.Rows;
    private static Result<Unit> Fail(string code, string message) => Result<Unit>.Failure(code, message);
}
