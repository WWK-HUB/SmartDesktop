using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;
using Xunit.Abstractions;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

/// <summary>
/// G2 真实写入关卡（B-03）。默认 Skip，且必须显式允许真实写入：
/// SMARTDESKTOP_WINDOWS_GATE=1 + SMARTDESKTOP_G2_ALLOW_REAL_WRITE=1，
/// 只能在授权的独立测试账号或可回退 VM 中运行，日常桌面禁止执行。
/// </summary>
[Collection("ManualWindowsGate")]
public sealed class G2GateTests(ITestOutputHelper output)
{
    [ManualWindowsWriteFact]
    [Trait("Category", "ManualWindowsGate")]
    public async Task G2_01_move_one_icon_readback_and_restore()
    {
        var store = new TempFileSnapshotStore();
        output.WriteLine($"快照目录：{store.DirectoryPath}");
        await using var adapter = new WindowsShellAdapter(store);

        var scan = await adapter.ScanDesktopAsync();
        Assert.True(scan.Ok, $"{scan.Code}: {scan.Message}");
        var snapshot = scan.Data!;
        var item = snapshot.Items.FirstOrDefault(candidate =>
            candidate.Movable && candidate.CurrentCell is not null &&
            candidate.Kind is ItemKind.Shortcut or ItemKind.File or ItemKind.Folder);
        Assert.NotNull(item);
        var originalCell = item!.CurrentCell!;
        var targetCell = FindFreeCell(snapshot, originalCell);
        output.WriteLine($"目标图标={item.DisplayName} 原格点=({originalCell.Col},{originalCell.Row}) " +
                         $"目标格点=({targetCell.Col},{targetCell.Row})");

        var movePlan = PlanMoveOne(snapshot, item.ItemId, targetCell);
        var saved = await store.SaveSnapshotAsync(snapshot, SnapshotKind.PreArrange);
        Assert.True(saved.Ok, saved.Message);

        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, movePlan.PlanId, snapshot.SnapshotId,
            movePlan.Digest, DateTimeOffset.UtcNow, false);
        var executed = await adapter.ExecutePlanAsync(movePlan, snapshot, saved.Data!, approval);
        Assert.True(executed.Ok, $"{executed.Code}: {executed.Message}");
        Assert.Equal(ExecutionStatus.Ok, executed.Data!.Status);
        var moved = executed.Data.ItemResults.Single(result => result.ItemId == item.ItemId);
        Assert.Equal(targetCell, moved.ActualCell);
        output.WriteLine($"移动回读：目标=({targetCell.Col},{targetCell.Row}) 实际={Format(moved.ActualCell)}");

        // 恢复：重新扫描后按原格点写回。
        var rescan = await adapter.ScanDesktopAsync();
        Assert.True(rescan.Ok, rescan.Message);
        var current = rescan.Data!;
        var restorePlan = PlanMoveOne(current, item.ItemId, originalCell);
        var restoreSaved = await store.SaveSnapshotAsync(current, SnapshotKind.PreArrange);
        Assert.True(restoreSaved.Ok, restoreSaved.Message);
        var restoreApproval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, restorePlan.PlanId,
            current.SnapshotId, restorePlan.Digest, DateTimeOffset.UtcNow, false);
        var restored = await adapter.ExecutePlanAsync(restorePlan, current, restoreSaved.Data!, restoreApproval);
        Assert.True(restored.Ok, $"{restored.Code}: {restored.Message}");
        Assert.Equal(ExecutionStatus.Ok, restored.Data!.Status);
        var back = restored.Data.ItemResults.Single(result => result.ItemId == item.ItemId);
        Assert.Equal(originalCell, back.ActualCell);
        output.WriteLine($"恢复回读：原格点=({originalCell.Col},{originalCell.Row}) 实际={Format(back.ActualCell)}");
    }

    private static string Format(Cell? cell) => cell is null ? "null" : $"({cell.Col},{cell.Row})";

    [ManualWindowsWriteFact]
    [Trait("Category", "ManualWindowsGate")]
    public async Task G2_05_restore_preview_and_restore_round_trip()
    {
        var store = new TempFileSnapshotStore();
        output.WriteLine($"快照目录：{store.DirectoryPath}");
        await using var adapter = new WindowsShellAdapter(store);

        var scan = await adapter.ScanDesktopAsync();
        Assert.True(scan.Ok, $"{scan.Code}: {scan.Message}");
        var before = scan.Data!;
        var item = before.Items.First(candidate =>
            candidate.Movable && candidate.CurrentCell is not null &&
            candidate.Kind is ItemKind.Shortcut or ItemKind.File or ItemKind.Folder);
        var originalCell = item.CurrentCell!;

        // 先把原始布局存成历史快照（恢复目标）。
        var history = await store.SaveSnapshotAsync(before, SnapshotKind.Manual);
        Assert.True(history.Ok, history.Message);
        var historyRecord = await store.LoadSnapshotAsync(history.Data!.RecordId);
        Assert.True(historyRecord.Ok, historyRecord.Message);

        // 移动一个图标制造差异。
        var targetCell = FindFreeCell(before, originalCell);
        var movePlan = PlanMoveOne(before, item.ItemId, targetCell);
        var preArrange = await store.SaveSnapshotAsync(before, SnapshotKind.PreArrange);
        var moveApproval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, movePlan.PlanId, before.SnapshotId,
            movePlan.Digest, DateTimeOffset.UtcNow, false);
        var moved = await adapter.ExecutePlanAsync(movePlan, before, preArrange.Data!, moveApproval);
        Assert.True(moved.Ok, $"{moved.Code}: {moved.Message}");
        Assert.Equal(ExecutionStatus.Ok, moved.Data!.Status);
        output.WriteLine($"移动：({originalCell.Col},{originalCell.Row}) → ({targetCell.Col},{targetCell.Row})");

        // 恢复：预览 → 备份当前 → 恢复。
        var currentScan = await adapter.ScanDesktopAsync();
        var current = currentScan.Data!;
        var preview = await adapter.PrepareRestoreAsync(historyRecord.Data!, current);
        Assert.True(preview.Ok, $"{preview.Code}: {preview.Message}");
        output.WriteLine($"恢复预览匹配 {preview.Data!.Matches.Length} 项");

        var preRestore = await store.SaveSnapshotAsync(current, SnapshotKind.PreRestore);
        Assert.True(preRestore.Ok, preRestore.Message);
        var restoreApproval = new Approval(Guid.NewGuid(), ApprovalAction.Restore, preview.Data.Plan.PlanId,
            current.SnapshotId, preview.Data.Plan.Digest, DateTimeOffset.UtcNow, false);
        var restored = await adapter.RestoreSnapshotAsync(preview.Data, current, preRestore.Data!, restoreApproval);
        Assert.True(restored.Ok, $"{restored.Code}: {restored.Message}");
        Assert.Equal(ExecutionStatus.Ok, restored.Data!.Status);
        var back = restored.Data.ItemResults.Single(result => result.ItemId == item.ItemId);
        Assert.Equal(originalCell, back.ActualCell);
        output.WriteLine($"恢复回读：({back.ActualCell!.Col},{back.ActualCell.Row}) 应为 ({originalCell.Col},{originalCell.Row})");
    }

    private static LayoutPlan PlanMoveOne(DesktopSnapshot snapshot, string itemId, Cell target)
    {
        var targets = snapshot.Items
            .Select(item => new TargetCell(item.ItemId, item.ItemId == itemId ? target : item.CurrentCell!))
            .ToArray();
        return ContractJson.Seal(new LayoutPlan(Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint,
            LayoutMode.Native, targets, [], PlanStatus.Valid, [], [], string.Empty, []));
    }

    private static Cell FindFreeCell(DesktopSnapshot snapshot, Cell original)
    {
        var used = snapshot.Items.Where(item => item.CurrentCell is not null)
            .Select(item => item.CurrentCell!)
            .ToHashSet();
        var candidates = new List<Cell>();
        for (var offset = 1; offset <= 3; offset++)
        {
            candidates.Add(new Cell(original.Col + offset, original.Row));
            candidates.Add(new Cell(original.Col - offset, original.Row));
        }

        candidates.Add(new Cell(original.Col, original.Row + 1));
        candidates.Add(new Cell(original.Col, original.Row - 1));

        foreach (var cell in candidates)
        {
            if (cell.Col >= 0 && cell.Row >= 0 && cell.Col < snapshot.Grid.Columns &&
                cell.Row < snapshot.Grid.Rows && !used.Contains(cell))
            {
                return cell;
            }
        }

        for (var row = 0; row < snapshot.Grid.Rows; row++)
        {
            for (var col = 0; col < snapshot.Grid.Columns; col++)
            {
                var cell = new Cell(col, row);
                if (!used.Contains(cell))
                {
                    return cell;
                }
            }
        }

        throw new InvalidOperationException("桌面没有空格可移动。");
    }
}
