using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;
using Xunit.Abstractions;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

/// <summary>
/// G2 真实负例关卡（B-03/B-04）。默认 Skip，双开关才运行，且只能在可回退的隔离测试账号中执行。
/// 目标：在真实桌面上证明“身份变化后拒绝恢复”“桌面变化后拒绝批量执行”，且两次都不产生写入。
/// </summary>
[Collection("ManualWindowsGate")]
public sealed class G2NegativeGateTests(ITestOutputHelper output)
{
    [ManualWindowsWriteFact]
    [Trait("Category", "ManualWindowsGate")]
    public async Task G2_07_restore_preview_rejects_after_real_identity_change()
    {
        var store = new TempFileSnapshotStore();
        output.WriteLine($"快照目录：{store.DirectoryPath}");
        await using var adapter = new WindowsShellAdapter(store);

        var scan = await adapter.ScanDesktopAsync();
        Assert.True(scan.Ok, $"{scan.Code}: {scan.Message}");
        var before = scan.Data!;
        var candidate = FirstMovableShortcut(before);
        var path = ResolveDesktopPath(candidate);
        output.WriteLine($"身份变化目标={candidate.DisplayName} 路径={path}");

        var history = await store.SaveSnapshotAsync(before, SnapshotKind.Manual);
        Assert.True(history.Ok, history.Message);
        var record = await store.LoadSnapshotAsync(history.Data!.RecordId);
        Assert.True(record.Ok, record.Message);

        var renamed = path + ".g2-renamed";
        File.Move(path, renamed);
        try
        {
            var rescan = await adapter.ScanDesktopAsync();
            Assert.True(rescan.Ok, rescan.Message);
            Assert.DoesNotContain(rescan.Data!.Items, item => item.PersistentKey == candidate.PersistentKey);

            var preview = await adapter.PrepareRestoreAsync(record.Data!, rescan.Data!);

            Assert.False(preview.Ok, "改名后仍允许恢复，持久身份校验失效。");
            Assert.Equal(ErrorCodes.RestoreIdentityMismatch, preview.Code);
            output.WriteLine($"身份变化后恢复预览被拒：{preview.Code} {preview.Message}");
        }
        finally
        {
            File.Move(renamed, path);
        }

        var final = await adapter.ScanDesktopAsync();
        Assert.True(final.Ok, final.Message);
        Assert.Contains(final.Data!.Items, item => item.PersistentKey == candidate.PersistentKey);
        output.WriteLine("测试文件已改回原名。");
    }

    [ManualWindowsWriteFact]
    [Trait("Category", "ManualWindowsGate")]
    public async Task G2_08_batch_plan_rejected_after_real_desktop_change()
    {
        var store = new TempFileSnapshotStore();
        output.WriteLine($"快照目录：{store.DirectoryPath}");
        await using var adapter = new WindowsShellAdapter(store);

        var scan = await adapter.ScanDesktopAsync();
        Assert.True(scan.Ok, $"{scan.Code}: {scan.Message}");
        var before = scan.Data!;
        var movables = before.Items
            .Where(item => item.Movable && item.CurrentCell is not null &&
                           item.Kind is ItemKind.Shortcut or ItemKind.File or ItemKind.Folder)
            .Take(2)
            .ToArray();
        Assert.True(movables.Length >= 2, "负例关卡至少需要 2 个可移动图标。");

        var free = FreeCells(before, movables.Length);
        var assignment = movables.Select((item, index) => (item.ItemId, Cell: free[index]))
            .ToDictionary(pair => pair.ItemId, pair => pair.Cell, StringComparer.Ordinal);
        var targets = before.Items
            .Select(item => new TargetCell(item.ItemId,
                assignment.TryGetValue(item.ItemId, out var cell) ? cell : item.CurrentCell!))
            .ToArray();
        var plan = ContractJson.Seal(new LayoutPlan(Guid.NewGuid(), before.SnapshotId, before.Fingerprint,
            LayoutMode.Native, targets, [], PlanStatus.Valid, [], [], string.Empty, []));
        var saved = await store.SaveSnapshotAsync(before, SnapshotKind.PreArrange);
        Assert.True(saved.Ok, saved.Message);

        // 计划生成后真实改变桌面（改名），再执行：必须按 PLAN_STALE 拒绝且 0 写入。
        var candidate = movables.First(item => item.Kind == ItemKind.Shortcut);
        var path = ResolveDesktopPath(candidate);
        var renamed = path + ".g2-changed";
        File.Move(path, renamed);
        try
        {
            var approval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, plan.PlanId, before.SnapshotId,
                plan.Digest, DateTimeOffset.UtcNow, false);
            var executed = await adapter.ExecutePlanAsync(plan, before, saved.Data!, approval);

            Assert.False(executed.Ok, "桌面已变化仍执行旧计划。");
            Assert.Equal(ErrorCodes.PlanStale, executed.Code);
            output.WriteLine($"桌面变化后执行被拒：{executed.Code} {executed.Message}");

            var after = await adapter.ScanDesktopAsync();
            Assert.True(after.Ok, after.Message);
            foreach (var item in movables)
            {
                // 被改名的图标身份已变化，旧 persistentKey 不再存在；其余图标必须仍在原位。
                var current = after.Data!.Items.FirstOrDefault(candidateItem =>
                    candidateItem.PersistentKey == item.PersistentKey);
                if (current is null)
                {
                    continue;
                }

                Assert.Equal(item.CurrentCell, current.CurrentCell);
            }

            output.WriteLine("复扫确认所有图标仍在原位（0 写入）。");
        }
        finally
        {
            File.Move(renamed, path);
        }
    }

    private static DesktopItem FirstMovableShortcut(DesktopSnapshot snapshot) =>
        snapshot.Items.First(item =>
            item.Kind == ItemKind.Shortcut && item.Movable && item.CurrentCell is not null &&
            item.PersistentKey is not null);

    private static string ResolveDesktopPath(DesktopItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.PersistentKey) && File.Exists(item.PersistentKey))
        {
            return item.PersistentKey;
        }

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var direct = Path.Combine(desktop, item.DisplayName + ".lnk");
        if (File.Exists(direct))
        {
            return direct;
        }

        throw new InvalidOperationException($"找不到测试快捷方式：{item.DisplayName}（{item.PersistentKey}）");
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
            throw new InvalidOperationException("桌面空格不足以做负例关卡。");
        }

        return free;
    }
}