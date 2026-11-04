using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests;

public sealed class WindowsGateTests
{
    [Fact]
    public async Task Unimplemented_shell_refuses_to_report_a_real_scan()
    {
        var result = await new WindowsShellAdapter().ScanDesktopAsync();
        Assert.False(result.Ok);
        Assert.Null(result.Data);
    }

    [Fact(Skip = "G1：待 B 在独立 Windows 11 测试环境验证，只读证据见 docs/testing/G1-G3.md。")]
    [Trait("Category", "ManualWindowsGate")]
    public void G1_real_scan_and_grid_calibration() => Assert.Fail("尚未实施真实 G1。");

    [Fact(Skip = "G2：待 B 提交移动、回读、恢复、过期与超时记录；本基线不执行真实桌面写入。")]
    [Trait("Category", "ManualWindowsGate")]
    public void G2_real_move_and_restore() => Assert.Fail("尚未实施真实 G2。");

    [Fact(Skip = "G3：待 D 实测原生输入、系统快捷键、Explorer/DPI，不可由 Mock 替代。")]
    [Trait("Category", "ManualWindowsGate")]
    public void G3_real_zones_compatibility() => Assert.Fail("尚未实施真实 G3。");
}
