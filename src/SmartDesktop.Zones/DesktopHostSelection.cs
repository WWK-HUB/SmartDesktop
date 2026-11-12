using System.Runtime.InteropServices;
using System.Text;
using SmartDesktop.Contracts;

namespace SmartDesktop.Zones;

internal sealed record DesktopHostWindow(nint Handle, bool Worker, bool Visible, int Width, int Height, uint Dpi,
    uint Process);

/// <summary>
/// D: picks an existing WorkerW that sits behind the icon view in the same z-order and matches the
/// desktop size, DPI and Shell process. Input order is sibling z-order, front to back. It never
/// creates, reorders or restarts Explorer windows.
/// </summary>
internal static class DesktopHostSelection
{
    internal static nint Select(IReadOnlyList<DesktopHostWindow> siblings, nint anchor, int width, int height,
        uint dpi, uint process)
    {
        if (anchor == 0 || width <= 0 || height <= 0 || dpi == 0 || process == 0) return 0;
        var behind = false;
        foreach (var window in siblings)
        {
            if (window.Handle == anchor)
            {
                behind = true;
                continue;
            }
            if (!behind) continue;
            if (window.Worker && window.Visible && window.Width == width && window.Height == height &&
                window.Dpi == dpi && window.Process == process) return window.Handle;
        }
        return 0;
    }
}

/// <summary>
/// Finds the icon host (the window that owns SHELLDLL_DefView) and then the WorkerW behind it.
/// Explorer places that WorkerW either beside the icon view inside Progman or as a top-level
/// sibling; both layouts are tried, and a missing host is reported instead of guessed.
/// </summary>
internal static class DesktopHostFinder
{
    internal static nint Find(DisplayInfo display, out string reason)
    {
        reason = string.Empty;
        if (display.WidthPixels <= 0 || display.HeightPixels <= 0 || display.DpiX <= 0)
        {
            reason = "DISPLAY_INFO_INVALID";
            return 0;
        }

        var iconHost = FindIconHost();
        if (iconHost == 0)
        {
            reason = "ICON_HOST_MISSING";
            return 0;
        }
        var iconView = FindWindowEx(iconHost, 0, "SHELLDLL_DefView", null);
        if (iconView == 0)
        {
            reason = "ICON_VIEW_MISSING";
            return 0;
        }
        GetWindowThreadProcessId(iconHost, out var processId);
        if (processId == 0)
        {
            reason = "ICON_HOST_PROCESS_UNKNOWN";
            return 0;
        }

        var width = display.WidthPixels;
        var height = display.HeightPixels;
        var dpi = (uint)display.DpiX;
        var process = (uint)processId;

        var childHost = DesktopHostSelection.Select(
            CollectZOrder(GetWindow(iconHost, GwChild), GwHwndNext), iconView, width, height, dpi, process);
        if (childHost != 0) return childHost;

        var topHost = DesktopHostSelection.Select(
            CollectZOrder(GetTopWindow(0), GwHwndNext), iconHost, width, height, dpi, process);
        if (topHost != 0) return topHost;

        reason = "WORKER_HOST_MISSING";
        return 0;
    }

    /// <summary>读取当前桌面图标宿主的真实几何与 DPI（只读），供测试工具合成与桌面一致的输入。</summary>
    internal static DisplayInfo? ProbeDisplay()
    {
        var iconHost = FindIconHost();
        if (iconHost == 0 || !GetWindowRect(iconHost, out var rect)) return null;
        var dpi = GetDpiForWindow(iconHost);
        if (dpi == 0) return null;
        return new DisplayInfo(1, rect.Right - rect.Left, rect.Bottom - rect.Top, (int)dpi, (int)dpi,
            "g3-probe-session", false, true);
    }

    /// <summary>诊断用：列出图标宿主、其子窗口和顶层 WorkerW 的实际几何/DPI/进程，不修改任何窗口。</summary>
    internal static IReadOnlyList<string> Explain(DisplayInfo display)
    {
        var lines = new List<string>();
        var iconHost = FindIconHost();
        lines.Add($"iconHost=0x{iconHost:X}");
        if (iconHost == 0) return lines;
        var iconView = FindWindowEx(iconHost, 0, "SHELLDLL_DefView", null);
        GetWindowThreadProcessId(iconHost, out var processId);
        lines.Add($"iconView=0x{iconView:X} hostPid={processId} expected={display.WidthPixels}x{display.HeightPixels}@{display.DpiX}");

        var children = CollectZOrder(GetWindow(iconHost, GwChild), GwHwndNext);
        var behind = false;
        foreach (var window in children)
        {
            if (window.Handle == iconView) behind = true;
            lines.Add($"child 0x{window.Handle:X} worker={window.Worker} visible={window.Visible} " +
                      $"{window.Width}x{window.Height} dpi={window.Dpi} pid={window.Process} behindIconView={behind}");
        }

        foreach (var window in CollectZOrder(GetTopWindow(0), GwHwndNext))
        {
            if (window.Worker || window.Handle == iconHost)
                lines.Add($"top 0x{window.Handle:X} worker={window.Worker} visible={window.Visible} " +
                          $"{window.Width}x{window.Height} dpi={window.Dpi} pid={window.Process}");
        }
        return lines;
    }

    internal static nint FindIconHost()
    {
        nint found = 0;
        EnumWindows((hwnd, _) =>
        {
            if (FindWindowEx(hwnd, 0, "SHELLDLL_DefView", null) == 0) return true;
            found = hwnd;
            return false;
        }, 0);
        return found;
    }

    private static List<DesktopHostWindow> CollectZOrder(nint first, uint next)
    {
        var windows = new List<DesktopHostWindow>();
        var current = first;
        for (var i = 0; i < 512 && current != 0; i++)
        {
            windows.Add(Describe(current));
            current = GetWindow(current, next);
        }
        return windows;
    }

    private static DesktopHostWindow Describe(nint hwnd)
    {
        var className = new StringBuilder(256);
        var length = GetClassName(hwnd, className, className.Capacity);
        GetWindowThreadProcessId(hwnd, out var processId);
        var visible = IsWindowVisible(hwnd);
        var hasRect = GetWindowRect(hwnd, out var rect);
        var width = hasRect ? rect.Right - rect.Left : 0;
        var height = hasRect ? rect.Bottom - rect.Top : 0;
        var dpi = GetDpiForWindow(hwnd);
        return new DesktopHostWindow(hwnd, length > 0 && className.ToString() == "WorkerW", visible, width, height,
            dpi, (uint)processId);
    }

    private const uint GwHwndNext = 2;
    private const uint GwChild = 5;

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowEx(nint parent, nint after, string? className, string? windowName);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint hwnd, uint command);

    [DllImport("user32.dll")]
    private static extern nint GetTopWindow(nint hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
    private static extern int GetClassName(nint hwnd, StringBuilder name, int maxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, out int processId);
}
