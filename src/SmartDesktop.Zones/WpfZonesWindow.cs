using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using SmartDesktop.Contracts;

namespace SmartDesktop.Zones;

/// <summary>
/// D: B1 prototype. Creates one HwndSource as a WS_CHILD of the WorkerW that already sits behind the
/// desktop icons, so it is born behind them instead of being re-parented afterwards (WPF top-level
/// windows do not survive SetParent and never render). It is disabled, no-activate, click-through and
/// never topmost. Any native step that fails throws and the overlay hides.
/// </summary>
internal sealed class WpfZonesWindowFactory : IZonesWindowFactory
{
    public IZonesWindow Create() => new WpfZonesWindow();
}

internal sealed class WpfZonesWindow : IZonesWindow
{
    private HwndSource? _source;
    private bool _disposed;

    public bool IsVisible => _source is not null && IsWindowVisible(_source.Handle);

    public void Show(IReadOnlyList<Zone> zones, DesktopGrid grid)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new InvalidOperationException("视觉层必须在 STA UI 线程创建。");

        if (_source is null)
        {
            var host = DesktopHostFinder.Find(grid.Display, out var reason);
            if (host == 0) throw new InvalidOperationException("找不到图标后的桌面背景窗口：" + reason);
            var parameters = new HwndSourceParameters("SmartDesktop Zones",
                grid.Display.WidthPixels, grid.Display.HeightPixels)
            {
                ParentWindow = host,
                WindowStyle = WsChild | WsDisabled,
                ExtendedWindowStyle = WsExNoActivate | WsExTransparent | WsExToolWindow,
                UsesPerPixelTransparency = true,
                PositionX = 0,
                PositionY = 0
            };
            var source = new HwndSource(parameters);
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
            source.AddHook(WindowHook);
            _source = source;
        }

        Render(zones, grid);
        _ = ShowWindow(_source.Handle, SwShowNoActivate);
        if (!IsWindowVisible(_source.Handle))
            throw new InvalidOperationException("视觉层显示后仍不可见。");
    }

    public void Hide()
    {
        if (_disposed || _source is null) return;
        _ = ShowWindow(_source.Handle, SwHide);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var source = _source;
        _source = null;
        if (source is null) return;
        _ = ShowWindow(source.Handle, SwHide);
        source.RemoveHook(WindowHook);
        source.Dispose();
    }

    private void Render(IReadOnlyList<Zone> zones, DesktopGrid grid)
    {
        if (_source is null) return;
        var visual = new DrawingVisual();
        var transform = _source.CompositionTarget.TransformFromDevice;
        var originX = grid.Origin?.X ?? 0;
        var originY = grid.Origin?.Y ?? 0;
        using (var drawing = visual.RenderOpen())
        {
            foreach (var zone in zones.Where(zone => zone.VisualEnabled))
            {
                var start = transform.Transform(new System.Windows.Point(
                    originX + (double)zone.Col * grid.SpacingX, originY + (double)zone.Row * grid.SpacingY));
                var end = transform.Transform(new System.Windows.Point(
                    originX + ((double)zone.Col + zone.Width) * grid.SpacingX,
                    originY + ((double)zone.Row + zone.Height) * grid.SpacingY));
                var bounds = new Rect(start, end);
                drawing.DrawRoundedRectangle(
                    new SolidColorBrush(Color.FromArgb(70, 43, 87, 130)), new Pen(Brushes.SlateGray, 1), bounds, 8, 8);
                drawing.PushClip(new RectangleGeometry(bounds));
                drawing.DrawText(new FormattedText(zone.Title, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                        new Typeface("Segoe UI"), 12, Brushes.White, grid.Display.DpiX / 96d),
                    new System.Windows.Point(start.X + 6, start.Y + 4));
                drawing.Pop();
            }
        }
        _source.RootVisual = visual;
    }

    /// <summary>点击穿透 + 不激活；消息里不处理任何输入语义，只让原生桌面继续收到输入。</summary>
    private static nint WindowHook(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case 0x0084: // WM_NCHITTEST
                handled = true;
                return -1; // HTTRANSPARENT
            case 0x0021: // WM_MOUSEACTIVATE
                handled = true;
                return 3; // MA_NOACTIVATE
            default:
                return 0;
        }
    }

    private const int WsChild = 0x40000000;
    private const int WsDisabled = 0x08000000;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const int SwHide = 0;
    private const int SwShowNoActivate = 4;

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hwnd, int command);
}
