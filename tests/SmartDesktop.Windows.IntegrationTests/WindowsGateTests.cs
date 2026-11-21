using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;
using Xunit.Abstractions;

namespace SmartDesktop.Windows.IntegrationTests;

/// <summary>
/// 真实 Windows 关卡。G1 需要 G1-01/G1-02 的真实证据，默认 Skip；
/// 设 SMARTDESKTOP_WINDOWS_GATE=1 后可在 IDE 测试资源管理器里直接运行。
/// Skip 不代表通过，也不允许改成空断言。
/// </summary>
[Collection("ManualWindowsGate")]
public sealed class WindowsGateTests(ITestOutputHelper output)
{
    [ManualWindowsGateFact]
    [Trait("Category", "ManualWindowsGate")]
    public async Task G1_01_scan_reads_every_visible_icon_and_calibrates_the_grid()
    {
        await using var adapter = new WindowsShellAdapter();

        var first = await adapter.ScanDesktopAsync();
        Assert.True(first.Ok, $"{first.Code}: {first.Message}");
        var snapshot = first.Data!;

        var lines = new List<string>
        {
            "[G1-01] 只读扫描（本关卡不调用任何写入入口）",
            $"items={snapshot.Items.Length} columns={snapshot.Grid.Columns} rows={snapshot.Grid.Rows}",
            $"spacing={snapshot.Grid.SpacingX}x{snapshot.Grid.SpacingY} origin={snapshot.Grid.Origin!.X},{snapshot.Grid.Origin.Y}",
            $"display={snapshot.Grid.Display.WidthPixels}x{snapshot.Grid.Display.HeightPixels} dpi={snapshot.Grid.Display.DpiX} monitors={snapshot.Grid.Display.MonitorCount}",
            $"session={snapshot.Grid.Display.ShellSessionId}",
            $"flags: autoArrange={snapshot.Grid.Display.AutoArrange} iconsVisible={snapshot.Grid.Display.IconsVisible}",
            $"calibrated={snapshot.Grid.Calibrated} canWrite={snapshot.CanWrite}",
            $"kinds={string.Join(',', snapshot.Items.GroupBy(item => item.Kind).Select(group => $"{group.Key}={group.Count()}"))} movable={snapshot.Items.Count(item => item.Movable)}",
            $"cells={snapshot.Items.Count(item => item.CurrentCell is not null)} distinctCells={snapshot.Items.Where(item => item.CurrentCell is not null).Select(item => item.CurrentCell!).Distinct().Count()}",
            $"fingerprint={snapshot.Fingerprint}",
            $"warnings({snapshot.Warnings.Length})={string.Join(" | ", snapshot.Warnings)}"
        };
        foreach (var line in lines)
        {
            output.WriteLine(line);
        }

        Assert.Equal(ContractJson.ComputeFingerprint(snapshot), snapshot.Fingerprint);
        Assert.Equal(ContractVersion.Schema, snapshot.SchemaVersion);
        Assert.True(snapshot.Grid.Columns > 0 && snapshot.Grid.Rows > 0);
        Assert.True(snapshot.Grid.SpacingX > 0 && snapshot.Grid.SpacingY > 0);
        Assert.NotNull(snapshot.Grid.Origin);
        Assert.All(snapshot.Items, item => Assert.False(string.IsNullOrEmpty(item.ItemId)));
        Assert.Equal(snapshot.Items.Length,
            snapshot.Items.Select(item => item.ItemId).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(snapshot.Items.Count(item => item.CurrentCell is not null),
            snapshot.Items.Where(item => item.CurrentCell is not null)
                .Select(item => item.CurrentCell!).Distinct().Count());

        // 只读证据：内容未变的重扫必须复用同一版本，且同一份快照不会被写操作改动。
        var second = await adapter.ScanDesktopAsync();
        Assert.True(second.Ok, $"{second.Code}: {second.Message}");
        Assert.Equal(snapshot.Fingerprint, second.Data!.Fingerprint);
        Assert.Equal(snapshot.SnapshotId, second.Data.SnapshotId);

        var plan = new LayoutPlan(Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint, LayoutMode.Native,
            [], [], PlanStatus.Valid, [], [], string.Empty, []);
        var reference = new SnapshotRef(Guid.NewGuid(), snapshot.SnapshotId, DateTimeOffset.UtcNow, "manual-gate");
        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, plan.PlanId, snapshot.SnapshotId,
            string.Empty, DateTimeOffset.UtcNow, false);
        var refused = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);
        Assert.False(refused.Ok);
        // B-03 起写入管线已实现：空计划/空摘要应被确认为无效，而不是“未实现”；两者都必须是 0 写入。
        Assert.Contains(refused.Code, new[] { ErrorCodes.NotImplemented, ErrorCodes.ApprovalInvalid, ErrorCodes.PlanBlocked });

        var afterRefusal = await adapter.ScanDesktopAsync();
        Assert.Equal(snapshot.Fingerprint, afterRefusal.Data!.Fingerprint);
        output.WriteLine($"写入次数=0（执行入口返回 {refused.Code}，扫描前后指纹一致）");
    }

    [ManualWindowsGateFact]
    [Trait("Category", "ManualWindowsGate")]
    public async Task G1_02_auto_arrange_hidden_icons_and_view_failure_are_rejected()
    {
        await using var adapter = new WindowsShellAdapter();

        var scan = await adapter.ScanDesktopAsync();
        if (!scan.Ok)
        {
            output.WriteLine($"扫描被拒绝：{scan.Code} / {scan.Message}");
            // 只有「桌面图标被隐藏」才允许走失败分支；视图链路本身失败必须让本关卡红，不能被当成通过。
            Assert.Equal(ErrorCodes.ScanUnavailable, scan.Code);
            Assert.Contains("图标未显示", scan.Message, StringComparison.Ordinal);
            Assert.Equal(0, adapter.DispatchedWriteBatches);
            return;
        }

        var snapshot = scan.Data!;
        output.WriteLine($"autoArrange={snapshot.Grid.Display.AutoArrange} " +
                         $"iconsVisible={snapshot.Grid.Display.IconsVisible} " +
                         $"calibrated={snapshot.Grid.Calibrated} canWrite={snapshot.CanWrite}");
        output.WriteLine($"warnings={string.Join(" | ", snapshot.Warnings)}");

        // 安全性质：只要有一个硬条件不满足，就绝不允许报告可写；报告可写时四个条件必须同时成立。
        var blocked = snapshot.Grid.Display.AutoArrange
                      || !snapshot.Grid.Display.IconsVisible
                      || snapshot.Grid.Display.MonitorCount != 1
                      || !snapshot.Grid.Calibrated
                      || snapshot.Items.Any(item => item.CurrentCell is null);
        if (blocked)
        {
            Assert.False(snapshot.CanWrite);
        }

        if (snapshot.CanWrite)
        {
            Assert.False(blocked);
            Assert.True(snapshot.Grid.SpacingX > 0 && snapshot.Grid.SpacingY > 0);
        }

        if (snapshot.Grid.Display.AutoArrange)
        {
            Assert.Contains(snapshot.Warnings,
                warning => warning.StartsWith("AUTO_ARRANGE_ENABLED", StringComparison.Ordinal));
        }

        var plan = new LayoutPlan(Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint, LayoutMode.Native,
            [], [], PlanStatus.Valid, [], [], string.Empty, []);
        var reference = new SnapshotRef(Guid.NewGuid(), snapshot.SnapshotId, DateTimeOffset.UtcNow, "manual-gate");
        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, plan.PlanId, snapshot.SnapshotId,
            string.Empty, DateTimeOffset.UtcNow, false);
        var refused = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);
        Assert.False(refused.Ok);
        if (!snapshot.CanWrite)
        {
            Assert.Equal(ErrorCodes.ScanIncomplete, refused.Code);
        }
        else
        {
            Assert.Contains(refused.Code, new[] { ErrorCodes.ApprovalInvalid, ErrorCodes.PlanBlocked });
        }
        Assert.Equal(0, adapter.DispatchedWriteBatches);
        output.WriteLine($"写入批次={adapter.DispatchedWriteBatches}（执行入口返回 {refused.Code}）");
    }

    [Fact(Skip = "G2：待 B 提交移动、回读、恢复、过期与超时记录；第 1 阶段不执行真实桌面写入。")]
    [Trait("Category", "ManualWindowsGate")]
    public void G2_real_move_and_restore() => Assert.Fail("尚未实施真实 G2。");

    [Fact(Skip = "G3：待 D 实测原生输入、系统快捷键、Explorer/DPI，不可由 Mock 替代。")]
    [Trait("Category", "ManualWindowsGate")]
    public void G3_real_zones_compatibility() => Assert.Fail("尚未实施真实 G3。");
}
