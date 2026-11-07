using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using SmartDesktop.Contracts;

namespace SmartDesktop.Zones;

/// <summary>
/// D: B1 prototype. Creates one transparent, non-activating, click-through window and parents it
/// behind the desktop icon list so it can never cover an application. Any native step that fails
/// throws, and the overlay hides instead of showing a half-attached surface.
/// G3 has not been recorded yet, so the overlay itself stays disabled by default.
/// </summary>
internal sealed class WpfZonesWindowFactory : IZonesWindowFactory
{
    public IZonesWindow Create() => new WpfZonesWindow();
}

internal sealed class WpfZonesWindow : IZonesWindow
{
    private Window? _window;
    private Canvas? _canvas;
    private bool _attached;
    private bool _disposed;

    public bool IsVisible => _window?.IsVisible == true;

    public void Show(IReadOnlyList<Zone> zones, DesktopGrid grid)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            throw new InvalidOperationException("视觉层必须在 STA UI 线程创建。");

        EnsureWindow();
        if (!_window!.IsVisible)
        {
            // Keep the surface invisible until it is behind the icons; a top-level flash would be a G3-02 defect.
            _window.Opacity = 0;
            _window.Show();
        }
        if (!_attached)
        {
            AttachBehindDesktopIcons(_window, grid.Display);
            _attached = true;
        }
        // Render only after the HWND exists, so GetDpi reflects the real monitor scaling.
        Render(zones, grid);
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
        _disposed = true;
        var window = _window;
        _window = null;
        _canvas = null;
        if (window is null) return;
        try
        {
            window.Hide();
            window.Close();
        }
        catch (InvalidOperationException)
        {
        }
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
        _window.SourceInitialized += (_, _) => ApplyNonActivatingStyles(_window);
    }

    private void Render(IReadOnlyList<Zone> zones, DesktopGrid grid)
    {
        if (_canvas is null || _window is null) return;
        _canvas.Children.Clear();
        var scale = VisualTreeHelper.GetDpi(_window).DpiScaleX;
        if (scale <= 0) scale = 1;
        var originX = grid.Origin?.X ?? 0;
        var originY = grid.Origin?.Y ?? 0;

        foreach (var zone in zones)
        {
            var left = (originX + zone.Col * grid.SpacingX) / scale;
            var top = (originY + zone.Row * grid.SpacingY) / scale;
            var width = zone.Width * grid.SpacingX / scale;
            var height = zone.Height * grid.SpacingY / scale;
            var border = new Border
            {
                Width = Math.Max(0, width),
                Height = Math.Max(0, height),
                Background = new SolidColorBrush(Color.FromArgb(46, 64, 120, 220)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(120, 64, 120, 220)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Child = new TextBlock
                {
                    Text = zone.Title,
                    Margin = new Thickness(8, 4, 0, 0),
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromArgb(150, 30, 60, 120))
                }
            };
            Canvas.SetLeft(border, left);
            Canvas.SetTop(border, top);
            _canvas.Children.Add(border);
        }
    }

    private static void ApplyNonActivatingStyles(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) throw new InvalidOperationException("视觉层窗口句柄不可用。");
        var style = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
        style |= WsExNoActivate | WsExTransparent | WsExToolWindow;
        style &= ~WsExAppWindow;
        SetWindowLongPtr(handle, GwlExStyle, new IntPtr(style));
    }

    /// <summary>
    /// Uses an existing WorkerW that already sits behind the icon view (child layout first, then the
    /// classic top-level layout). It never sends WorkerW creation messages, reorders Explorer windows
    /// or restarts Explorer; an unknown layout fails and the overlay stays hidden.
    /// </summary>
    private static void AttachBehindDesktopIcons(Window window, DisplayInfo display)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) throw new InvalidOperationException("视觉层窗口句柄不可用。");

        var host = DesktopHostFinder.Find(display, out var reason);
        if (host == IntPtr.Zero) throw new InvalidOperationException("找不到图标后的桌面背景窗口：" + reason);

        if (SetParent(handle, host) == IntPtr.Zero && Marshal.GetLastWin32Error() != 0)
            throw new InvalidOperationException("无法把视觉层挂到桌面背景窗口。");

        if (!GetClientRect(host, out var rect))
            throw new InvalidOperationException("无法读取桌面背景窗口尺寸。");
        var width = Math.Max(1, rect.Right - rect.Left);
        var height = Math.Max(1, rect.Bottom - rect.Top);
        if (!SetWindowPos(handle, HwndBottom, 0, 0, width, height,
                SwpNoActivate | SwpShowWindow | SwpNoOwnerZOrder))
            throw new InvalidOperationException("无法把视觉层放到图标后方。");
    }

    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020L;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExAppWindow = 0x00040000L;
    private const long WsExNoActivate = 0x08000000L;
    private static readonly IntPtr HwndBottom = new(1);
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpNoOwnerZOrder = 0x0200;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr child, IntPtr newParent);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
