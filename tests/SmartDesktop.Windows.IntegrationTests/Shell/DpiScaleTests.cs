using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

/// <summary>
/// 回归：125% 缩放下屏幕尺寸被放大 1.25 倍，导致快照记录的 Display 与 Shell 窗口实际尺寸不符，
/// 分区在 Arm 阶段被拒绝（ZONES_UNAVAILABLE）。根因是把 System DPI Aware 当成 DPI 不感知。
/// </summary>
public sealed class DpiScaleTests
{
    [Theory]
    [InlineData(96, 0, 1.0)]
    [InlineData(96, 1, 1.0)]
    [InlineData(96, 2, 1.0)]
    [InlineData(120, 0, 1.25)]  // 不感知：逻辑像素，需要换算
    [InlineData(120, 1, 1.0)]   // System DPI Aware：已是物理像素，不能换算
    [InlineData(120, 2, 1.0)]   // Per-Monitor Aware：已是物理像素
    [InlineData(144, 0, 1.5)]
    [InlineData(144, 1, 1.0)]
    [InlineData(192, 1, 1.0)]
    public void Scales_only_unaware_processes(int dpi, int awareness, double expected) =>
        Assert.Equal(expected, ComDesktopProbe.DpiScale(dpi, awareness), 3);

    [Theory]
    [InlineData(120, 1, 1024, 768, 1024, 768)]   // System Aware 125%：不得放大
    [InlineData(120, 2, 1024, 768, 1024, 768)]   // Per-Monitor 125%：不得放大
    [InlineData(120, 0, 1024, 768, 1280, 960)]   // 不感知 125%：换算成物理像素
    [InlineData(96, 1, 1280, 800, 1280, 800)]    // 100%：恒定
    [InlineData(144, 1, 1920, 1080, 1920, 1080)]
    public void Physical_screen_size_matches_the_shell_window(
        int dpi, int awareness, int clientWidth, int clientHeight, int expectedWidth, int expectedHeight)
    {
        var scale = ComDesktopProbe.DpiScale(dpi, awareness);
        Assert.Equal(expectedWidth, (int)Math.Round(clientWidth * scale));
        Assert.Equal(expectedHeight, (int)Math.Round(clientHeight * scale));
    }

    /// <summary>
    /// 这正是 125% 上被破坏的不变式：探针算出的屏幕尺寸必须等于 Shell 窗口的物理尺寸，
    /// 否则 ZoneEnvironmentLease.Arm 会因 current.Width != display.WidthPixels 拒绝显示分区。
    /// </summary>
    [Fact]
    public void Probe_width_and_monitor_width_agree_at_125_percent()
    {
        const int dpi = 120;
        const int clientWidth = 1024;
        const int clientHeight = 768;

        var probeWidth = (int)Math.Round(clientWidth * ComDesktopProbe.DpiScale(dpi, awareness: 1));
        var probeHeight = (int)Math.Round(clientHeight * ComDesktopProbe.DpiScale(dpi, awareness: 1));

        Assert.Equal(clientWidth, probeWidth);
        Assert.Equal(clientHeight, probeHeight);
    }
}
