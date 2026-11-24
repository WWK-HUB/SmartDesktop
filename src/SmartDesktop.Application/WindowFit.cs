namespace SmartDesktop.Application;

/// <summary>窗口外框，单位都是 DIP。</summary>
public readonly record struct WindowFrame(double Left, double Top, double Width, double Height);

/// <summary>
/// 小屏与高缩放下的窗口适配。计划要求「默认约 1000×680，最低随工作区」，
/// 也就是说最小尺寸不能让窗口超出可见工作区：1280×720 在 150% 缩放下
/// 只有约 853×459 DIP 可用，1000×680 的最小高度必须让步。
/// 全是纯算术，不依赖 WPF，方便在无窗口环境里回归。
/// </summary>
public static class WindowFit
{
    /// <summary>窗口与工作区边缘之间保留的间隙，避免贴边被任务栏或圆角裁掉。</summary>
    public const double Gap = 8;

    /// <summary>
    /// 按工作区收窄窗口，并把位置夹回可见范围。
    /// <paramref name="desiredLeft"/> / <paramref name="desiredTop"/> 传 <see cref="double.NaN"/> 表示居中。
    /// </summary>
    public static (WindowFrame Frame, double MinWidth, double MinHeight) Apply(
        double workLeft,
        double workTop,
        double workWidth,
        double workHeight,
        double width,
        double height,
        double minWidth,
        double minHeight,
        double desiredLeft = double.NaN,
        double desiredTop = double.NaN)
    {
        // 极小工作区优先使用全部空间，仍把窗口限制在可见范围内。
        var availableWidth = Math.Min(workWidth, Math.Max(320, workWidth - Gap * 2));
        var availableHeight = Math.Min(workHeight, Math.Max(240, workHeight - Gap * 2));
        var floorWidth = Math.Min(minWidth, availableWidth);
        var floorHeight = Math.Min(minHeight, availableHeight);
        var actualWidth = Math.Clamp(width, floorWidth, availableWidth);
        var actualHeight = Math.Clamp(height, floorHeight, availableHeight);
        var left = double.IsNaN(desiredLeft)
            ? workLeft + (workWidth - actualWidth) / 2
            : desiredLeft;
        var top = double.IsNaN(desiredTop)
            ? workTop + (workHeight - actualHeight) / 2
            : desiredTop;
        var maxLeft = workLeft + Math.Max(0, workWidth - actualWidth);
        var maxTop = workTop + Math.Max(0, workHeight - actualHeight);
        return (
            new WindowFrame(
                Math.Clamp(left, workLeft, maxLeft),
                Math.Clamp(top, workTop, maxTop),
                actualWidth,
                actualHeight),
            floorWidth,
            floorHeight);
    }
}
