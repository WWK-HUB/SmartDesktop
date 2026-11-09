using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using SmartDesktop.Shell.Windows.Interop;

namespace SmartDesktop.Shell.Windows;

/// <summary>
/// 隐藏的顶层窗口，用于接收 WM_SETTINGCHANGE / WM_DISPLAYCHANGE 广播。
/// 注意：不能用 HWND_MESSAGE 消息专用窗口——系统广播消息不会发给消息专用窗口。
/// 窗口类在进程内只注册一次，因此 WndProc 必须是静态的，再按 HWND 分派到实例；
/// 否则第一个实例被回收后，类里保存的委托失效，后续窗口收不到任何消息。
/// 只能在 STA 线程创建与销毁（由 StaDispatcher 保证）。
/// </summary>
internal sealed class MessageWindow : IDisposable
{
    internal const uint WmSettingChange = 0x001A;
    internal const uint WmDisplayChange = 0x007E;
    internal const uint WmDpiChanged = 0x02E0;
    internal const uint WmThemeChanged = 0x031A;

    private static readonly object ClassGate = new();
    private static readonly ConcurrentDictionary<IntPtr, MessageWindow> Instances = new();
    private static readonly NativeMethods.WndProcDelegate WndProcThunk = StaticWndProc;
    private static IntPtr _classNamePointer;
    private static bool _classRegistered;

    private readonly Action<uint> _onMessage;
    private IntPtr _hwnd;
    private bool _disposed;

    internal MessageWindow(Action<uint> onMessage)
    {
        _onMessage = onMessage;
        EnsureClassRegistered();

        // 顶层但不可见：广播消息（WM_SETTINGCHANGE / WM_DISPLAYCHANGE）只会发给顶层窗口，
        // HWND_MESSAGE 的消息专用窗口收不到；不设 WS_VISIBLE 也不会出现在任务栏/Alt+Tab。
        _hwnd = NativeMethods.CreateWindowEx(0, _classNamePointer, IntPtr.Zero, 0, 0, 0, 0, 0,
            IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
        {
            throw new InvalidOperationException($"CreateWindowEx 失败：Win32 错误 {Marshal.GetLastWin32Error()}。");
        }

        Instances[_hwnd] = this;
    }

    internal bool IsCreated => _hwnd != IntPtr.Zero;

    private static void EnsureClassRegistered()
    {
        lock (ClassGate)
        {
            if (_classRegistered)
            {
                return;
            }

            _classNamePointer = Marshal.StringToHGlobalUni("SmartDesktop.ShellEnvNotify");
            var windowClass = new NativeMethods.WndClassEx
            {
                Size = (uint)Marshal.SizeOf<NativeMethods.WndClassEx>(),
                WndProc = Marshal.GetFunctionPointerForDelegate(WndProcThunk),
                Instance = IntPtr.Zero,
                ClassName = _classNamePointer
            };
            var atom = NativeMethods.RegisterClassEx(ref windowClass);
            if (atom == 0)
            {
                var error = Marshal.GetLastWin32Error();
                const int classExists = 1410;
                if (error != classExists)
                {
                    throw new InvalidOperationException($"RegisterClassEx 失败：Win32 错误 {error}。");
                }
            }

            _classRegistered = true;
        }
    }

    private static IntPtr StaticWndProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (Instances.TryGetValue(hwnd, out var instance) &&
            message is WmSettingChange or WmDisplayChange or WmDpiChanged or WmThemeChanged)
        {
            instance._onMessage(message);
        }

        return NativeMethods.DefWindowProc(hwnd, message, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_hwnd != IntPtr.Zero)
        {
            Instances.TryRemove(_hwnd, out _);
            NativeMethods.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
    }
}
