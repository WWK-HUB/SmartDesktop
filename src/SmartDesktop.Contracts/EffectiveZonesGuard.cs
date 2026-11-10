namespace SmartDesktop.Contracts;

public static class EffectiveZonesGuard
{
    public static Result<Unit> Validate(LayoutPlan plan, VerifiedActualState actual)
    {
        var current = actual.Snapshot;
        var report = actual.Execution;
        if (plan.Mode != LayoutMode.Zones || plan.Status != PlanStatus.Valid || plan.BlockingIssues.Length != 0 ||
            plan.Digest != ContractJson.ComputePlanDigest(plan) || current.SchemaVersion != ContractVersion.Schema ||
            current.Fingerprint != ContractJson.ComputeFingerprint(current) || !current.Grid.Calibrated || !current.CanWrite ||
            current.Grid.Origin is null || current.Grid.Columns <= 0 || current.Grid.Rows <= 0 ||
            current.Grid.SpacingX <= 0 || current.Grid.SpacingY <= 0 ||
            current.Grid.Display.MonitorCount != 1 || current.Grid.Display.AutoArrange || !current.Grid.Display.IconsVisible ||
            report.Status != ExecutionStatus.Ok || report.PlanId != plan.PlanId || report.ActualFingerprint != current.Fingerprint ||
            plan.TargetCells.Length != current.Items.Length || report.ItemResults.Length != current.Items.Length ||
            current.Items.Select(i => i.ItemId).Distinct(StringComparer.Ordinal).Count() != current.Items.Length ||
            plan.TargetCells.Select(t => t.ItemId).Distinct(StringComparer.Ordinal).Count() != current.Items.Length ||
            plan.TargetCells.Select(t => t.Cell).Distinct().Count() != current.Items.Length ||
            report.ItemResults.Select(i => i.ItemId).Distinct(StringComparer.Ordinal).Count() != current.Items.Length)
            return Fail();
        foreach (var target in plan.TargetCells)
        {
            if (target.Cell.Col < 0 || target.Cell.Row < 0 || target.Cell.Col >= current.Grid.Columns || target.Cell.Row >= current.Grid.Rows ||
                !current.Items.Any(i => i.ItemId == target.ItemId && i.CurrentCell == target.Cell) ||
                !report.ItemResults.Any(i => i.ItemId == target.ItemId && i.Status == ExecutionStatus.Ok &&
                    i.TargetCell == target.Cell && i.ActualCell == target.Cell)) return Fail();
        }
        if (plan.Zones.Length == 0 || plan.Zones.Select(z => z.ZoneId).Distinct(StringComparer.Ordinal).Count() != plan.Zones.Length) return Fail();
        foreach (var zone in plan.Zones)
        {
            if (zone.Col < 0 || zone.Row < 0 || zone.Width <= 0 || zone.Height <= 0 ||
                (long)zone.Col + zone.Width > current.Grid.Columns || (long)zone.Row + zone.Height > current.Grid.Rows) return Fail();
        }
        for (var a = 0; a < plan.Zones.Length; a++)
            for (var b = a + 1; b < plan.Zones.Length; b++)
            {
                var first = plan.Zones[a];
                var second = plan.Zones[b];
                if ((long)first.Col < (long)second.Col + second.Width && (long)second.Col < (long)first.Col + first.Width &&
                    (long)first.Row < (long)second.Row + second.Height && (long)second.Row < (long)first.Row + first.Height) return Fail();
            }
        return Result<Unit>.Success(new());
    }

    public static Result<Unit> Validate(EffectiveZonesState state, DesktopSnapshot current)
    {
        if (state.State is not (VisualState.N or VisualState.Z) || state.ConfirmedPlan is null ||
            state.ActualSnapshotId != current.SnapshotId || state.ActualFingerprint != current.Fingerprint ||
            current.Fingerprint != ContractJson.ComputeFingerprint(current)) return Fail();
        var plan = state.ConfirmedPlan;
        var report = new ExecutionResult(plan.PlanId, ExecutionStatus.Ok, plan.TargetCells.Select(t =>
            new ItemExecutionResult(t.ItemId, t.Cell, current.Items.FirstOrDefault(i => i.ItemId == t.ItemId)?.CurrentCell,
                ExecutionStatus.Ok, null)).ToArray(), "", current.Fingerprint);
        return Validate(plan, new(current, report));
    }

    private static Result<Unit> Fail() => Result<Unit>.Failure(ErrorCodes.ZonesUnavailable,
        "分区不属于当前已核验成功布局，或显示环境/身份/坐标已变化；保持隐藏。此校验不授予Shell写入许可。");
}
