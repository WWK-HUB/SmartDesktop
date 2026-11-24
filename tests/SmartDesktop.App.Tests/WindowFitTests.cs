using SmartDesktop.Application;
using Xunit;

namespace SmartDesktop.App.Tests;

/// <summary>
/// 小屏验收：计划要求 1280×720 与 1366×768 在 100%/125%/150% 缩放下
/// 都能拿到可操作的窗口，所以这里按真实像素工作区换算成 DIP 再断言。
/// </summary>
public sealed class WindowFitTests
{
    // 1080p 屏在 125% 下的实际工作区（1920×1020 像素）正是本机现在的情形。
    private static (double Frame, double MinWidth, double MinHeight) Fit(
        double workWidth,
        double workHeight,
        double width = 1000,
        double height = 680,
        double minWidth = 760,
        double minHeight = 540) =>
        WindowFit.Apply(0, 0, workWidth, workHeight, width, height, minWidth, minHeight) is var result
            ? (result.Frame.Width, result.MinWidth, result.MinHeight)
            : default;

    [Theory]
    // 1280×720 减掉任务栏约 40 px，再按缩放换算成 DIP。
    [InlineData(1280, 680, 1.00)]
    [InlineData(1280, 680, 1.25)]
    [InlineData(1280, 680, 1.50)]
    // 1366×768 减掉任务栏约 48 px。
    [InlineData(1366, 720, 1.00)]
    [InlineData(1366, 720, 1.25)]
    [InlineData(1366, 720, 1.50)]
    public void ShrinksToFitTheSmallestSupportedScreens(double pixelWidth, double pixelHeight, double scale)
    {
        var workWidth = pixelWidth / scale;
        var workHeight = pixelHeight / scale;
        var (frameWidth, minWidth, minHeight) = Fit(workWidth, workHeight);

        Assert.True(frameWidth <= workWidth, $"window {frameWidth} DIP must fit work area {workWidth} DIP");
        Assert.True(minWidth <= workWidth, $"min width {minWidth} DIP must fit work area {workWidth} DIP");
        Assert.True(minHeight <= workHeight, $"min height {minHeight} DIP must fit work area {workHeight} DIP");
        // 能放下就保持计划里的默认与最小尺寸，只在真的放不下时才让步。
        if (workWidth >= 1000 + WindowFit.Gap * 2) Assert.Equal(1000, frameWidth);
        if (workHeight >= 680 + WindowFit.Gap * 2) Assert.Equal(680, WindowFit.Apply(0, 0, workWidth, workHeight, 1000, 680, 760, 540).Frame.Height);
        if (workWidth >= 760 + WindowFit.Gap * 2) Assert.Equal(760, minWidth);
        if (workHeight >= 540 + WindowFit.Gap * 2) Assert.Equal(540, minHeight);
    }

    [Fact]
    public void KeepsThePlannedSizeOnAnOrdinaryDesktop()
    {
        // 1080p / 125% 的本机工作区是 1536×816 DIP，两个方向都够放。
        var result = WindowFit.Apply(0, 0, 1536, 816, 1000, 680, 760, 540);
        Assert.Equal(1000, result.Frame.Width);
        Assert.Equal(680, result.Frame.Height);
        Assert.Equal(760, result.MinWidth);
        Assert.Equal(540, result.MinHeight);
        Assert.Equal(268, result.Frame.Left);
        Assert.Equal(68, result.Frame.Top);
    }

    [Fact]
    public void CentresInsideTheWorkAreaInsteadOfTheScreen()
    {
        // 副屏工作区不从 0 开始时（任务栏在左），居中必须相对工作区。
        var result = WindowFit.Apply(1920, 0, 1536, 816, 1000, 680, 760, 540);
        Assert.Equal(1920 + 268, result.Frame.Left);
        Assert.Equal(68, result.Frame.Top);
    }

    [Fact]
    public void PullsAnOffscreenWindowBackIntoView()
    {
        // 拔掉副屏后保存的位置可能落在可见范围之外，必须夹回来。
        var result = WindowFit.Apply(0, 0, 1536, 816, 1000, 680, 760, 540, desiredLeft: 2600, desiredTop: -400);
        Assert.Equal(536, result.Frame.Left);
        Assert.Equal(0, result.Frame.Top);
    }

    [Fact]
    public void ShrinksTheMinimumBeforeTheWindow()
    {
        // 150% 下的 1280×720 只剩约 853×453 DIP：最小高度必须先让步，
        // 否则窗口会比屏幕还高，标题栏和底部按钮都点不到。
        // 留出 8 DIP 的边距后，可用高度是 453 - 16 = 437，宽度是 853 - 16 = 837。
        var result = WindowFit.Apply(0, 0, 853, 453, 1000, 680, 760, 540);
        Assert.Equal(437, result.Frame.Height);
        Assert.Equal(437, result.MinHeight);
        Assert.Equal(837, result.Frame.Width);
        Assert.Equal(760, result.MinWidth);
    }

    [Fact]
    public void AWorkAreaSmallerThanTheFallbackMinimumStillContainsTheFrame()
    {
        var result = WindowFit.Apply(80, 10, 305, 225, 1000, 680, 760, 540);
        Assert.Equal(new WindowFrame(80, 10, 305, 225), result.Frame);
        Assert.Equal(305, result.MinWidth);
        Assert.Equal(225, result.MinHeight);
    }
}
