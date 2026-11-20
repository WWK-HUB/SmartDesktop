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
    public async Task G2_06_batch_move_readback_and_restore()
    {
        const int batchSize = 5;
        var store = new TempFileSnapshotStore();
        await using var adapter = new WindowsShellAdapter(store);

        var scan = await adapter.ScanDesktopAsync();
        Assert.True(scan.Ok, $"{scan.Code}: {scan.Message}");
        var before = scan.Data!;
        var movables = before.Items
            .Where(item => item.Movable && item.CurrentCell is not null &&
                           item.Kind is ItemKind.Shortcut or ItemKind.File or ItemKind.Folder)
            .Take(batchSize)
            .ToArray();
        Assert.True(movables.Length >= 2, "批量关卡至少需要 2 个可移动图标。");

        var free = FreeCells(before, movables.Length);
        var assignment = movables.Select((item, index) => (item.ItemId, Cell: free[index]))
            .ToDictionary(pair => pair.ItemId, pair => pair.Cell, StringComparer.Ordinal);
        var targets = before.Items
            .Select(item => new TargetCell(item.ItemId,
                assignment.TryGetValue(item.ItemId, out var cell) ? cell : item.CurrentCell!))
            .ToArray();
        var plan = ContractJson.Seal(new LayoutPlan(Guid.NewGuid(), before.SnapshotId, before.Fingerprint,
            LayoutMode.Native, targets, [], PlanStatus.Valid, [], [], string.Empty, []));

        var snapshot = await store.SaveSnapshotAsync(before, SnapshotKind.PreArrange);
        Assert.True(snapshot.Ok, snapshot.Message);
        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, plan.PlanId, before.SnapshotId,
            plan.Digest, DateTimeOffset.UtcNow, false);

        var executed = await adapter.ExecutePlanAsync(plan, before, snapshot.Data!, approval);
        Assert.True(executed.Ok, $"{executed.Code}: {executed.Message}");
        Assert.Equal(ExecutionStatus.Ok, executed.Data!.Status);

        var movedResults = executed.Data.ItemResults.Where(item => assignment.ContainsKey(item.ItemId)).ToArray();
        Assert.All(movedResults, item =>
        {
            Assert.Equal(assignment[item.ItemId], item.TargetCell);
            Assert.Equal(item.TargetCell, item.ActualCell);
        });
        output.WriteLine($"批量规模={movedResults.Length}");
        foreach (var item in movedResults)
        {
            output.WriteLine($"  {item.ItemId} → 目标 {Format(item.TargetCell)}，回读 {Format(item.ActualCell)}");
        }

        // 恢复回原位，保持桌面干净。
        var rescan = await adapter.ScanDesktopAsync();
        var current = rescan.Data!;
        var restoreTargets = current.Items
            .Select(item =>
            {
                var original = before.Items.First(candidate => candidate.ItemId == item.ItemId);
                return new TargetCell(item.ItemId, original.CurrentCell!);
            })
            .ToArray();
        var restorePlan = ContractJson.Seal(new LayoutPlan(Guid.NewGuid(), current.SnapshotId, current.Fingerprint,
            LayoutMode.Native, restoreTargets, [], PlanStatus.Valid, [], [], string.Empty, []));
        var restoreSnapshot = await store.SaveSnapshotAsync(current, SnapshotKind.PreArrange);
        var restoreApproval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, restorePlan.PlanId,
            current.SnapshotId, restorePlan.Digest, DateTimeOffset.UtcNow, false);
        var restored = await adapter.ExecutePlanAsync(restorePlan, current, restoreSnapshot.Data!, restoreApproval);
        Assert.True(restored.Ok, $"{restored.Code}: {restored.Message}");
        Assert.Equal(ExecutionStatus.Ok, restored.Data!.Status);
        output.WriteLine("已恢复原位。");
    }

    private static List<Cell> FreeCells(DesktopSnapshot snapshot, int count)
    {
        var used = snapshot.Items.Where(item => item.CurrentCell is not null)
            .Select(item => item.CurrentCell!)
            .ToHashSet();
        var free = new List<Cell>(count);
        for (var row = 0; row < snapshot.Grid.Rows && free.Count < count; row++)
        {
            for (var col = 0; col < snapshot.Grid.Columns && free.Count < count; col++)
            {
                var cell = new Cell(col, row);
                if (!used.Contains(cell))
                {
                    free.Add(cell);
                }
            }
        }

        if (free.Count < count)
        {
            throw new InvalidOperationException("桌面空格不足以做批量关卡。");
        }

        return free;
    }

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

    [ManualWindowsWriteFact]
    [Trait("Category", "ManualWindowsGate")]
    public async Task G2_04_dispatched_write_timeout_requires_explicit_recovery()
    {
        // This only delays delivery of the result. The COM dispatch and readback below are real.
        var testIcon = Environment.GetEnvironmentVariable("SMARTDESKTOP_G2_TEST_ICON");
        Assert.True(testIcon?.StartsWith("SD-G2-04-", StringComparison.Ordinal) == true,
            "请在隔离桌面创建 SD-G2-04- 开头的合成快捷方式，并设置 SMARTDESKTOP_G2_TEST_ICON 为其显示名。");
        var evidenceDirectory = Directory.CreateTempSubdirectory("smartdesktop-g2-04-");
        var marker = Path.Combine(evidenceDirectory.FullName, "pending");
        var store = new TempFileSnapshotStore();
        using var release = new ManualResetEventSlim(false);
        var writer = new DelayedRealWriter(release);
        WindowsShellAdapter Open(IShellWriter shellWriter) =>
            new(new ComDesktopProbe(), shellWriter, store, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10),
                WindowsShellAdapter.DefaultDebounce, () => DateTimeOffset.UtcNow, false,
                writeInterlock: new WriteInterlock(marker));
        static Approval Approve(LayoutPlan plan, ApprovalAction action) => new(Guid.NewGuid(), action,
            plan.PlanId, plan.SourceSnapshotId, plan.Digest, DateTimeOffset.UtcNow, false);

        var before = default(DesktopSnapshot)!;
        var saved = default(SnapshotRef)!;
        var traceId = "";
        await using (var first = Open(writer))
        {
            var scan = await first.ScanDesktopAsync();
            Assert.True(scan.Ok && scan.Data?.CanWrite == true, $"隔离桌面不可写：{scan.Code}");
            before = scan.Data!;
            var item = Assert.Single(before.Items, candidate =>
                string.Equals(candidate.DisplayName, testIcon, StringComparison.Ordinal) &&
                candidate.Kind == ItemKind.Shortcut && candidate.Movable && candidate.CurrentCell is not null);
            var target = FindFreeCell(before, item.CurrentCell!);
            var plan = PlanMoveOne(before, item.ItemId, target);
            var backup = await store.SaveSnapshotAsync(before, SnapshotKind.PreArrange);
            Assert.True(backup.Ok, backup.Code);
            saved = backup.Data!;
            try
            {
                var result = await first.ExecutePlanAsync(plan, before, saved, Approve(plan, ApprovalAction.Arrange));
                Assert.Equal(ExecutionStatus.Unknown, result.Data?.Status);
                Assert.Equal(1, first.DispatchedWriteBatches);
                traceId = result.TraceId;
                Assert.Equal(traceId, result.Data!.TraceId);
                var rejected = await first.ExecutePlanAsync(plan, before, saved, Approve(plan, ApprovalAction.Arrange));
                Assert.Equal(ErrorCodes.ExecutionUnknown, rejected.Code);
                Assert.Equal(ErrorCodes.Busy, (await first.TryUnlockAsync(before, true)).Code);
                Assert.Equal(1, first.DispatchedWriteBatches);
                output.WriteLine($"unknown={result.Data.Status} blocked={rejected.Code} batches=1 traceId={traceId}");
            }
            finally { release.Set(); }

            var read = await first.ScanDesktopAsync();
            Assert.True(read.Ok, read.Code);
            Assert.True(first.HasPendingWrite);
            Assert.Equal(target, read.Data!.Items.Single(current => current.ItemId == item.ItemId).CurrentCell);
            Assert.Equal(ExecutionStatus.Ok, writer.Outcome?.Status);
        }

        await using var reopened = Open(new ComShellWriter());
        var after = await reopened.ScanDesktopAsync();
        Assert.True(after.Ok, after.Code);
        Assert.True(reopened.HasPendingWrite);
        Assert.Equal(traceId, reopened.WriteStatus.TraceId);
        Assert.False((await reopened.TryUnlockAsync(after.Data!, false)).Ok);
        Assert.Equal(0, reopened.DispatchedWriteBatches);
        var unlocked = await reopened.TryUnlockAsync(after.Data!, true);
        Assert.True(unlocked.Ok, unlocked.Code);
        Assert.Equal(traceId, unlocked.TraceId);
        var fresh = await reopened.ScanDesktopAsync();
        Assert.True(fresh.Ok, fresh.Code);
        Assert.NotEqual(after.Data!.SnapshotId, fresh.Data!.SnapshotId);
        var record = await store.LoadSnapshotAsync(saved.RecordId);
        Assert.True(record.Ok, record.Code);
        var restore = await reopened.PrepareRestoreAsync(record.Data!, fresh.Data);
        Assert.True(restore.Ok, restore.Code);
        var preRestore = await store.SaveSnapshotAsync(fresh.Data, SnapshotKind.PreRestore);
        Assert.True(preRestore.Ok, preRestore.Code);
        var completed = await reopened.RestoreSnapshotAsync(restore.Data!, fresh.Data, preRestore.Data!,
            Approve(restore.Data!.Plan, ApprovalAction.Restore));
        Assert.Equal(ExecutionStatus.Ok, completed.Data?.Status);
        Assert.Equal(1, reopened.DispatchedWriteBatches);
        var final = await reopened.ScanDesktopAsync();
        Assert.True(final.Ok, final.Code);
        Assert.Equal(before.Fingerprint, final.Data!.Fingerprint);
        output.WriteLine($"unlock={unlocked.Code} restore={completed.Data!.Status} batches=1 initialFingerprintRestored=true");
    }

    private sealed class DelayedRealWriter(ManualResetEventSlim release) : IShellWriter
    {
        private readonly ComShellWriter _inner = new();
        internal ShellWriteOutcome? Outcome { get; private set; }

        public ShellWriteOutcome Write(LayoutPlan plan, DesktopSnapshot source, WriteAttempt attempt)
        {
            var result = _inner.Write(plan, source, attempt);
            Outcome = result;
            if (result.Sent && !release.Wait(TimeSpan.FromSeconds(30)))
                throw new TimeoutException("测试未及时放行 STA。");
            return result;
        }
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
