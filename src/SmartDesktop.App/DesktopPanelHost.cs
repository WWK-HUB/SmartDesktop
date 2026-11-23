using System.Runtime.InteropServices;

namespace SmartDesktop.App;

internal static class DesktopPanelHost
{
    private const uint PreviousWindow = 3;
    private const int ExtendedStyle = -20;
    private const long ToolWindow = 0x80;
    private const long AppWindow = 0x40000;
    private const uint KeepSizePositionAndFocus = 0x0001 | 0x0002 | 0x0010 | 0x0200;

    internal static void MarkToolWindow(nint window)
    {
        var style = GetWindowLongPtr(window, ExtendedStyle).ToInt64();
        _ = SetWindowLongPtr(window, ExtendedStyle, new nint((style | ToolWindow) & ~AppWindow));
    }

    // Keep these top-level tools immediately above Explorer's desktop, below ordinary apps.
    // They retain their own HWND for focus and OLE drops.
    internal static void Restack(nint[] panels)
    {
        if (panels.Length == 0) return;
        var desktop = GetShellWindow();
        if (desktop == 0) return;
        var iconHost = FindIconHost(desktop);

        if (Array.IndexOf(panels, GetWindow(iconHost, PreviousWindow)) >= 0)
        {
            var cursor = iconHost;
            var adjacent = 0;
            while (Array.IndexOf(panels, cursor = GetWindow(cursor, PreviousWindow)) >= 0)
                adjacent++;
            if (adjacent == panels.Length) return;
        }

        var anchor = GetWindow(iconHost, PreviousWindow);
        while (anchor != 0 && Array.IndexOf(panels, anchor) >= 0)
            anchor = GetWindow(anchor, PreviousWindow);
        foreach (var panel in panels)
        {
            if (SetWindowPos(panel, anchor, 0, 0, 0, 0, KeepSizePositionAndFocus))
                anchor = panel;
        }
    }

    internal static bool IsPointerOverDesktop()
    {
        var desktop = GetShellWindow();
        if (desktop == 0 || !GetCursorPos(out var point)) return false;
        var target = GetAncestor(WindowFromPoint(point), 2); // GA_ROOT
        return target != 0 && (target == desktop || target == FindIconHost(desktop));
    }

    private static nint FindIconHost(nint desktop)
    {
        _ = GetWindowThreadProcessId(desktop, out var explorer);
        var iconHost = desktop;
        EnumWindows((hwnd, parameter) =>
        {
            _ = GetWindowThreadProcessId(hwnd, out var process);
            if (process != explorer || !IsWindowVisible(hwnd) ||
                FindWindowEx(hwnd, 0, "SHELLDLL_DefView", null) == 0) return true;
            iconHost = hwnd;
            return false;
        }, 0);
        return iconHost;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenPoint
    {
        public int X;
        public int Y;
    }

    private delegate bool EnumCallback(nint window, nint parameter);

    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out ScreenPoint point);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(ScreenPoint point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumCallback callback, nint parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string name, string? title);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint window, int index, nint value);
}
