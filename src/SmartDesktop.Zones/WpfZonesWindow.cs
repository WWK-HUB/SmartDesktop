using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using SmartDesktop.Contracts;

namespace SmartDesktop.Zones;

/// <summary>
/// D: B1 prototype, non-activating visual layer (design candidate 2). A transparent, click-through,
/// non-activating window kept at the bottom of the top-level z-order: above the desktop and below every
/// application, so it never covers a window and never takes focus. It never moves icons and never writes
/// to the Shell. Phase-one G3 is recorded; production opt-in and new lifecycle validation remain separate.
/// </summary>
internal sealed class WpfZonesWindowFactory : IZonesWindowFactory
{
    public IZonesWindow Create() => new WpfZonesWindow();
}

internal sealed class WpfZonesWindow : IZonesEnvironmentWindow
{
    private Window? _window;
    private Canvas? _canvas;
    private bool _disposed;
    private ZoneEnvironmentMonitor? _monitor;
    public event Action? EnvironmentInvalidated;

    public bool IsVisible => _window?.IsVisible == true;

    public void Show(IReadOnlyList<Zone> zones, DesktopGrid grid)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new InvalidOperationException("视觉层必须在 STA UI 线程创建。");

        EnsureWindow();
        var handle = new WindowInteropHelper(_window!).EnsureHandle();
        ApplyNonActivatingStyles(handle);
        _monitor ??= new ZoneEnvironmentMonitor(handle, () => EnvironmentInvalidated?.Invoke());
        _monitor.ValidateAndStart(grid.Display);
        Render(zones, grid);
        if (!_window!.IsVisible)
        {
            // Keep the surface invisible until it is at the bottom of the z-order; a top-level flash
            // would be a G3-02 defect.
            _window.Opacity = 0;
            _window.Show();
            if (handle == IntPtr.Zero) throw new InvalidOperationException("视觉层窗口句柄不可用。");
            ApplyNonActivatingStyles(handle);
            if (!SetWindowPos(handle, HwndBottom, 0, 0, 0, 0,
                    SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder | SwpShowWindow))
                throw new InvalidOperationException("无法把视觉层放到窗口最底层。");
        }
        _window.Opacity = 1;
    }

    public void Hide()
    {
        if (_disposed) return;
        if (_window is { IsVisible: true }) _window.Hide();
    }

    public void Dispose()
    {
        if (_disposed) return;
        var window = _window;
        _monitor?.Dispose();
        _monitor = null;
        EnvironmentInvalidated = null;
        if (window is null) { _disposed = true; return; }
        window.Hide();
        window.Close();
        _disposed = true;
        _window = null;
        _canvas = null;
    }

    private void EnsureWindow()
    {
        if (_window is not null) return;
        _canvas = new Canvas();
        _window = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false,
            Opacity = 0,
            Focusable = false,
            IsHitTestVisible = false,
            Topmost = false,
            Left = SystemParameters.VirtualScreenLeft,
            Top = SystemParameters.VirtualScreenTop,
            Width = SystemParameters.VirtualScreenWidth,
            Height = SystemParameters.VirtualScreenHeight,
            Content = _canvas
        };
    }

    private void Render(IReadOnlyList<Zone> zones, DesktopGrid grid)
    {
        if (_canvas is null || _window is null) return;
        _canvas.Children.Clear();
        var dpi = VisualTreeHelper.GetDpi(_window);
        var scale = dpi.DpiScaleX;
        var scaleY = dpi.DpiScaleY;
        if (scale <= 0 || scaleY <= 0) throw new InvalidOperationException("窗口DPI无效。");
        var originX = grid.Origin?.X ?? 0;
        var originY = grid.Origin?.Y ?? 0;

        foreach (var zone in zones.Where(zone => zone.VisualEnabled))
        {
            var left = (originX + zone.Col * grid.SpacingX) / scale;
            var top = (originY + zone.Row * grid.SpacingY) / scaleY;
            var width = zone.Width * grid.SpacingX / scale;
            var height = zone.Height * grid.SpacingY / scaleY;
            var border = new Border
            {
                Width = Math.Max(0, width),
                Height = Math.Max(0, height),
                Background = new SolidColorBrush(Color.FromArgb(70, 43, 87, 130)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(140, 43, 87, 130)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Child = new TextBlock
                {
                    Text = zone.Title,
                    Margin = new Thickness(8, 4, 0, 0),
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromArgb(160, 20, 40, 80))
                }
            };
            Canvas.SetLeft(border, left);
            Canvas.SetTop(border, top);
            _canvas.Children.Add(border);
        }
    }

    private static void ApplyNonActivatingStyles(IntPtr handle)
    {
        var style = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
        style |= WsExNoActivate | WsExTransparent | WsExToolWindow;
        style &= ~WsExAppWindow;
        Marshal.SetLastPInvokeError(0);
        var previous = SetWindowLongPtr(handle, GwlExStyle, new IntPtr(style));
        if (previous == IntPtr.Zero && Marshal.GetLastPInvokeError() != 0)
            throw new InvalidOperationException("设置非激活样式失败。");
    }

    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020L;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExAppWindow = 0x00040000L;
    private const long WsExNoActivate = 0x08000000L;
    private static readonly IntPtr HwndBottom = new(1);
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private const uint SwpShowWindow = 0x0040;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
}
