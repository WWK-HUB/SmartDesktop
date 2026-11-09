using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests;

/// <summary>
/// 真实 Windows 关卡。全部保持 Skip，直到 B 在独立测试账号/VM 上按 docs/testing/G1-G3.md 留下证据；
/// Skip 不代表通过，也不允许改成空断言。
/// </summary>
public sealed class WindowsGateTests
{
    [Fact(Skip = "G1：待 B 在独立 Windows 11 测试账号/VM 执行扫描、核对身份/坐标/间距并留证据。")]
    [Trait("Category", "ManualWindowsGate")]
    public async Task G1_real_scan_and_grid_calibration()
    {
        await using var adapter = new WindowsShellAdapter();

        var result = await adapter.ScanDesktopAsync();

        Assert.True(result.Ok, $"{result.Code}: {result.Message}");
        var snapshot = result.Data!;
        Assert.Equal(ContractJson.ComputeFingerprint(snapshot), snapshot.Fingerprint);
        Assert.Equal(ContractVersion.Schema, snapshot.SchemaVersion);
        Assert.True(snapshot.Grid.Columns > 0 && snapshot.Grid.Rows > 0);
        Assert.True(snapshot.Grid.SpacingX > 0 && snapshot.Grid.SpacingY > 0);
        Assert.NotNull(snapshot.Grid.Origin);
        Assert.All(snapshot.Items, item => Assert.False(string.IsNullOrEmpty(item.ItemId)));
        // 只读关卡：不调用任何写入入口，写入次数必须为 0。
    }

    [Fact(Skip = "G1-02：自动排列开启、图标隐藏、视图获取失败三种情况需人工切换设置后各扫一次。")]
    [Trait("Category", "ManualWindowsGate")]
    public void G1_02_environment_rejections_need_manual_setting_changes() =>
        Assert.Fail("尚未在独立环境执行 G1-02；三种设置组合必须由本人手动切换并记录返回码与写入次数 0。");

    [Fact(Skip = "G2：待 B 提交移动、回读、恢复、过期与超时记录；第 1 阶段不执行真实桌面写入。")]
    [Trait("Category", "ManualWindowsGate")]
    public void G2_real_move_and_restore() => Assert.Fail("尚未实施真实 G2。");

    [Fact(Skip = "G3：待 D 实测原生输入、系统快捷键、Explorer/DPI，不可由 Mock 替代。")]
    [Trait("Category", "ManualWindowsGate")]
    public void G3_real_zones_compatibility() => Assert.Fail("尚未实施真实 G3。");
}
