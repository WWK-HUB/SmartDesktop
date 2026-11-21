using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using System.Windows.Threading;
using SmartDesktop.Contracts;

namespace SmartDesktop.Zones;

internal sealed record ZoneEnvironment(nint Shell, uint Process, int Width, int Height, uint Dpi, bool Available);

/// <summary>Read-only observation. Never creates/reparents Explorer windows or changes the desktop.</summary>
internal sealed class ZoneEnvironmentMonitor : IDisposable
{
    private readonly nint _hwnd;
    private readonly HwndSource _source;
    private readonly DispatcherTimer _timer;
    private readonly ZoneEnvironmentLease _lease;
    private readonly uint _taskbarCreated;
    private bool _disposed;
    private bool _registered;

    public ZoneEnvironmentMonitor(nint hwnd, Action invalidate)
    {
        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd) ?? throw new InvalidOperationException("窗口消息源不可用。");
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        _timer = new DispatcherTimer(DispatcherPriority.Send, _source.Dispatcher) { Interval = TimeSpan.FromMilliseconds(250) };
        _lease = new ZoneEnvironmentLease(() => { _timer.Stop(); invalidate(); });
        _timer.Tick += Poll;
        _source.AddHook(Hook);
        _registered = WTSRegisterSessionNotification(hwnd, 0);
        if (!_registered)
        {
            Dispose();
            throw new InvalidOperationException("会话通知注册失败，不能安全显示分区。");
        }
    }

    public void ValidateAndStart(DisplayInfo display)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _lease.Arm(Probe(_hwnd), display);
        _timer.Start(); // Also monitor while purely hidden: the cached layout must still be invalidated.
    }

    private void Poll(object? sender, EventArgs args)
    {
        if (_disposed || !_lease.IsArmed) return;
        try { _lease.Observe(Probe(_hwnd)); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Signal(); }
    }
    private void Signal()
    {
        if (!_disposed) _lease.Invalidate();
    }
    private nint Hook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg is 0x007E or 0x02E0 or 0x001A or 0x02B1 || (_taskbarCreated != 0 && (uint)msg == _taskbarCreated)) Signal();
        // WM_NCHITTEST / WM_MOUSEACTIVATE: defensive only, layered WS_EX_TRANSPARENT supplies
        // cross-process input transparency. No messages are forwarded to other processes.
        if (msg == 0x0084) { handled = true; return -1; }
        if (msg == 0x0021) { handled = true; return 3; }
        return 0;
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _lease.Clear();
        _timer.Stop();
        _timer.Tick -= Poll;
        _source.RemoveHook(Hook);
        if (_registered) WTSUnRegisterSessionNotification(_hwnd);
        _registered = false;
    }

    private static ZoneEnvironment Probe(nint ownWindow)
    {
        var shell = DesktopHostFinder.FindIconHost();
        GetWindowThreadProcessId(shell, out var process);
        var hasRect = GetWindowRect(shell, out var rect);
        var valid = shell != 0 && process != 0 && hasRect;
        var dpi = GetDpiForWindow(shell);
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        var foreground = GetForegroundWindow();
        GetWindowThreadProcessId(foreground, out var foregroundProcess);
        var hasForegroundRect = GetWindowRect(foreground, out var front);
        // Our own windows are never an obstacle: the application shell may sit on top of the desktop at
        // any size or scale, and the overlay must still show over it.
        var fullScreen = IsForeignFullScreen(
            foreground, ownWindow, foregroundProcess, process, (uint)Environment.ProcessId,
            hasForegroundRect, front.Left, front.Top, front.Right, front.Bottom,
            rect.Left, rect.Top, rect.Right, rect.Bottom);
        var desktop = OpenInputDesktop(0, false, 1); // DESKTOP_READOBJECTS, no write/switch rights.
        var unlocked = false;
        if (desktop != 0)
        {
            try
            {
                var name = new StringBuilder(256);
                unlocked = GetUserObjectInformation(desktop, 2, name, name.Capacity * 2, out _) &&
                    string.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseDesktop(desktop); }
        }
        return new(shell, process, width, height, dpi,
            valid && dpi != 0 && width > 0 && height > 0 && GetSystemMetrics(80) == 1 && unlocked && !fullScreen);
    }

    /// <summary>
    /// A full-screen foreign window hides the desktop and therefore the zones overlay, so the overlay
    /// must stay hidden while one is in front. Windows of our own process are not such an obstacle:
    /// the overlay is parked at the bottom of the z-order, so it never covers them, and a maximised
    /// application window would otherwise report a phantom ZONES_UNAVAILABLE.
    /// </summary>
    internal static bool IsForeignFullScreen(
        nint foreground,
        nint ownWindow,
        uint foregroundProcess,
        uint shellProcess,
        uint ownProcess,
        bool hasForegroundRect,
        int frontLeft,
        int frontTop,
        int frontRight,
        int frontBottom,
        int shellLeft,
        int shellTop,
        int shellRight,
        int shellBottom)
        => foreground != 0 && foreground != ownWindow && foregroundProcess != shellProcess &&
            foregroundProcess != ownProcess && hasForegroundRect &&
            frontLeft <= shellLeft && frontTop <= shellTop && frontRight >= shellRight && frontBottom >= shellBottom;

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(nint desktop);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetUserObjectInformationW")]
    private static extern bool GetUserObjectInformation(nint handle, int index, StringBuilder buffer, int length, out int needed);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("wtsapi32.dll")] private static extern bool WTSRegisterSessionNotification(nint hwnd, uint flags);
    [DllImport("wtsapi32.dll")] private static extern bool WTSUnRegisterSessionNotification(nint hwnd);
}
