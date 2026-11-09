using System.Runtime.InteropServices;
using SmartDesktop.Shell.Windows.Interop;

namespace SmartDesktop.Shell.Windows;

/// <summary>
/// 消息专用窗口，用于接收显示环境事件。只能在 STA 线程创建与销毁（由 StaDispatcher 保证）。
/// </summary>
internal sealed class MessageWindow : IDisposable
{
    internal const uint WmSettingChange = 0x001A;
    internal const uint WmDisplayChange = 0x007E;
    internal const uint WmDpiChanged = 0x02E0;

    private static readonly IntPtr HwndMessage = new(-3);
    private static readonly object ClassGate = new();
    private static bool _classRegistered;

    private readonly NativeMethods.WndProcDelegate _wndProc;
    private readonly IntPtr _classNamePointer;
    private readonly Action<uint> _onMessage;
    private IntPtr _hwnd;
    private bool _disposed;

    internal MessageWindow(Action<uint> onMessage)
    {
        _onMessage = onMessage;
        _wndProc = WndProc;
        _classNamePointer = Marshal.StringToHGlobalUni("SmartDesktop.ShellEnvNotify");

        lock (ClassGate)
        {
            if (!_classRegistered)
            {
                var windowClass = new NativeMethods.WndClassEx
                {
                    Size = (uint)Marshal.SizeOf<NativeMethods.WndClassEx>(),
                    WndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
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

        _hwnd = NativeMethods.CreateWindowEx(0, _classNamePointer, IntPtr.Zero, 0, 0, 0, 0, 0,
            HwndMessage, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
        {
            throw new InvalidOperationException($"CreateWindowEx 失败：Win32 错误 {Marshal.GetLastWin32Error()}。");
        }
    }

    internal bool IsCreated => _hwnd != IntPtr.Zero;

    private IntPtr WndProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message is WmSettingChange or WmDisplayChange or WmDpiChanged)
        {
            _onMessage(message);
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
            NativeMethods.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }

        Marshal.FreeHGlobal(_classNamePointer);
    }
}
