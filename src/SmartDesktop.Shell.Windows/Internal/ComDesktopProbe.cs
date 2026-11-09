using System.Diagnostics;
using System.Runtime.InteropServices;
using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows.Interop;

namespace SmartDesktop.Shell.Windows;

/// <summary>
/// 只读 Shell 探针：IShellWindows → IShellBrowser → IShellView → IFolderView(2)。
/// 只调用读取方法；任何写入方法（SelectAndPositionItems 等）都不在此类型中出现。
/// </summary>
internal sealed class ComDesktopProbe : IDesktopProbe
{
    private const int SOk = 0;

    public ProbeResult Probe()
    {
        try
        {
            return ProbeCore();
        }
        catch (ProbeUnavailableException)
        {
            throw;
        }
        catch (COMException ex)
        {
            throw new ProbeUnavailableException(ProbeStage.View, ex.HResult, ex.Message);
        }
        catch (InvalidCastException ex)
        {
            throw new ProbeUnavailableException(ProbeStage.View, ex.HResult, ex.Message);
        }
        catch (Exception ex)
        {
            // 例如受限令牌下激活 ShellWindows 会抛 UnauthorizedAccessException(E_ACCESSDENIED)，
            // 必须转成可解释的扫描失败，不能让 UI 线程看到未处理异常。
            throw new ProbeUnavailableException(ProbeStage.View, ex.HResult,
                $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    private static ProbeResult ProbeCore()
    {
        var notes = new List<string>();
        var view = OpenDesktopView(out var shellView, out var hwnd);

        var count = ReadItemCount(view);
        var flags = ReadFlags(shellView, view, notes, out var flagsKnown);
        var (spacingX, spacingY, spacingFromView) = ReadSpacing(view, notes);
        var environment = ReadEnvironment(hwnd, flags, flagsKnown, spacingX, spacingY, spacingFromView);
        var items = ReadItems(view, count, notes);

        return new ProbeResult(environment, items, notes.ToArray());
    }

    private static IFolderView OpenDesktopView(out IShellView shellView, out IntPtr hwnd)
    {
        var windows = (IShellWindows)(object)new ShellWindowsClass();
        object location = ShellConstants.CsvDeskTop;
        object root = null!;
        var hr = windows.FindWindowSW(ref location, ref root, ShellConstants.SwcDesktop, out var desktopHwnd,
            ShellConstants.SwfoNeedDispatch, out var dispatch);
        if (hr != SOk || dispatch is null)
        {
            throw new ProbeUnavailableException(ProbeStage.Tab, hr, "FindWindowSW 未返回桌面视图。");
        }

        hwnd = desktopHwnd;

        var provider = dispatch as IServiceProviderNative
            ?? throw new ProbeUnavailableException(ProbeStage.Tab, 0, "桌面视图未实现 IServiceProvider。");
        var service = ShellGuids.TopLevelBrowser;
        var iid = ShellGuids.ShellBrowser;
        hr = provider.QueryService(ref service, ref iid, out var browserPointer);
        if (hr != SOk || browserPointer == IntPtr.Zero)
        {
            throw new ProbeUnavailableException(ProbeStage.Tab, hr, "QueryService(SID_STopLevelBrowser) 失败。");
        }

        var browser = TakeInterface<IShellBrowser>(browserPointer);
        hr = browser.QueryActiveShellView(out var viewPointer);
        if (hr != SOk || viewPointer == IntPtr.Zero)
        {
            throw new ProbeUnavailableException(ProbeStage.Tab, hr, "QueryActiveShellView 未返回视图。");
        }

        shellView = TakeInterface<IShellView>(viewPointer);
        return shellView as IFolderView
            ?? throw new ProbeUnavailableException(ProbeStage.View, 0, "视图未实现 IFolderView。");
    }

    private static T TakeInterface<T>(IntPtr pointer) where T : class
    {
        var instance = (T)Marshal.GetObjectForIUnknown(pointer);
        Marshal.Release(pointer);
        return instance;
    }

    private static int ReadItemCount(IFolderView view)
    {
        var hr = view.ItemCount(ShellConstants.SvgioAllView, out var count);
        if (hr != SOk)
        {
            throw new ProbeUnavailableException(ProbeStage.Enumeration, hr, "ItemCount 失败。");
        }

        return count;
    }

    private static uint ReadFlags(IShellView shellView, IFolderView view, List<string> notes, out bool flagsKnown)
    {
        if (shellView is IFolderView2 view2)
        {
            var hr = view2.GetCurrentFolderFlags(out var flags);
            if (hr == SOk)
            {
                flagsKnown = true;
                return flags;
            }

            notes.Add($"GetCurrentFolderFlags 失败（0x{hr:X8}），改用 IFolderView::GetAutoArrange。");
        }

        flagsKnown = false;
        var autoArrangeHr = view.GetAutoArrange();
        var flagsFallback = autoArrangeHr == SOk ? ShellConstants.FwfAutoArrange : 0u;
        notes.Add("视图标志不可用：自动排列取 GetAutoArrange，图标可见性未知。");
        return flagsFallback;
    }

    private static (int X, int Y, bool FromView) ReadSpacing(IFolderView view, List<string> notes)
    {
        if (view.GetSpacing(out var spacing) == SOk && spacing.X > 0 && spacing.Y > 0)
        {
            return (spacing.X, spacing.Y, true);
        }

        if (view.GetDefaultSpacing(out var fallback) == SOk && fallback.X > 0 && fallback.Y > 0)
        {
            notes.Add("GetSpacing 失败，改用 GetDefaultSpacing。");
            return (fallback.X, fallback.Y, true);
        }

        var x = NativeMethods.GetSystemParameterInt(NativeMethods.SpiIconHorizontalSpacing);
        var y = NativeMethods.GetSystemParameterInt(NativeMethods.SpiIconVerticalSpacing);
        notes.Add("视图间距不可用，改用 SystemParametersInfo。");
        return (x, y, false);
    }

    private static ProbeEnvironment ReadEnvironment(IntPtr hwnd, uint flags, bool flagsKnown,
        int spacingX, int spacingY, bool spacingFromView)
    {
        var monitorCount = NativeMethods.GetSystemMetrics(NativeMethods.SmCMonitors);
        var monitor = hwnd == IntPtr.Zero
            ? IntPtr.Zero
            : NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        int screenWidth = NativeMethods.GetSystemMetrics(NativeMethods.SmCxScreen);
        int screenHeight = NativeMethods.GetSystemMetrics(NativeMethods.SmCyScreen);
        int workWidth = screenWidth;
        int workHeight = screenHeight;
        if (monitor != IntPtr.Zero && NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            screenWidth = info.Monitor.Right - info.Monitor.Left;
            screenHeight = info.Monitor.Bottom - info.Monitor.Top;
            workWidth = info.Work.Right - info.Work.Left;
            workHeight = info.Work.Bottom - info.Work.Top;
        }

        var dpi = hwnd == IntPtr.Zero ? 0u : NativeMethods.GetDpiForWindow(hwnd);
        if (dpi == 0)
        {
            dpi = 96;
        }

        var (sessionId, version) = ReadSession(hwnd);
        var autoArrange = (flags & ShellConstants.FwfAutoArrange) != 0;
        var iconsVisible = !flagsKnown || (flags & ShellConstants.FwfNoIcons) == 0;

        return new ProbeEnvironment(monitorCount, screenWidth, screenHeight, workWidth, workHeight,
            (int)dpi, (int)dpi, sessionId, version, autoArrange, iconsVisible, flagsKnown, spacingX, spacingY,
            spacingFromView);
    }

    private static (string SessionId, string? Version) ReadSession(IntPtr hwnd)
    {
        uint processId = 0;
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out processId);
        }

        if (processId == 0)
        {
            return ($"hwnd-{hwnd.ToInt64():X}", null);
        }

        try
        {
            using var process = Process.GetProcessById((int)processId);
            var started = process.StartTime.ToUniversalTime().Ticks;
            string? version = null;
            try
            {
                version = process.MainModule?.FileVersionInfo.FileVersion;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // 无权限读取模块信息时不阻塞扫描，版本留空。
            }

            return ($"{processId}-{started}", version);
        }
        catch (ArgumentException)
        {
            return ($"{processId}-unknown", null);
        }
        catch (InvalidOperationException)
        {
            return ($"{processId}-unknown", null);
        }
    }

    private static ProbeItem[] ReadItems(IFolderView view, int count, List<string> notes)
    {
        var itemId = ShellGuids.ShellItem;
        var items = new List<ProbeItem>(count);
        for (var index = 0; index < count; index++)
        {
            var hr = view.Item(index, ref itemId, out var itemPointer);
            if (hr != SOk || itemPointer == IntPtr.Zero)
            {
                notes.Add($"第 {index} 项读取失败（0x{hr:X8}）。");
                items.Add(new ProbeItem("", $"#{index}", ItemKind.Unsupported, false, false, 0, 0));
                continue;
            }

            var item = TakeInterface<IShellItem>(itemPointer);
            var key = ReadDisplayName(item, ShellConstants.SigdnDesktopAbsoluteParsing);
            var displayName = ReadDisplayName(item, ShellConstants.SigdnNormalDisplay);
            if (string.IsNullOrEmpty(displayName))
            {
                displayName = key;
            }

            var attributes = 0u;
            if (item.GetAttributes(ShellConstants.SfgaoFolder | ShellConstants.SfgaoLink, out var value) == SOk)
            {
                attributes = value;
            }

            var (kind, movable) = Classify(key, attributes);
            var (positionKnown, x, y) = ReadPosition(view, item, notes, index);
            items.Add(new ProbeItem(key, displayName, kind, movable, positionKnown, x, y));
        }

        return items.ToArray();
    }

    private static string ReadDisplayName(IShellItem item, uint sigdn)
    {
        if (item.GetDisplayName(sigdn, out var pointer) != SOk || pointer == IntPtr.Zero)
        {
            return string.Empty;
        }

        try
        {
            return Marshal.PtrToStringUni(pointer) ?? string.Empty;
        }
        finally
        {
            Marshal.FreeCoTaskMem(pointer);
        }
    }

    private static (ItemKind Kind, bool Movable) Classify(string persistentKey, uint attributes)
    {
        if (string.IsNullOrEmpty(persistentKey))
        {
            return (ItemKind.Unsupported, false);
        }

        if (persistentKey.StartsWith("::{", StringComparison.Ordinal))
        {
            return (ItemKind.Special, false);
        }

        if ((attributes & ShellConstants.SfgaoFolder) != 0)
        {
            return (ItemKind.Folder, true);
        }

        if (persistentKey.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
            (attributes & ShellConstants.SfgaoLink) != 0)
        {
            return (ItemKind.Shortcut, true);
        }

        return (ItemKind.File, true);
    }

    private static (bool Known, int X, int Y) ReadPosition(IFolderView view, IShellItem item, List<string> notes, int index)
    {
        if (item is not IPersistIDList persist)
        {
            notes.Add($"第 {index} 项不支持 IPersistIDList，无法读取位置。");
            return (false, 0, 0);
        }

        if (persist.GetIDList(out var absolutePidl) != SOk || absolutePidl == IntPtr.Zero)
        {
            notes.Add($"第 {index} 项 GetIDList 失败，无法读取位置。");
            return (false, 0, 0);
        }

        try
        {
            var childPidl = NativeMethods.ILFindLastID(absolutePidl);
            if (childPidl == IntPtr.Zero)
            {
                notes.Add($"第 {index} 项 PIDL 无法定位最后一级。");
                return (false, 0, 0);
            }

            if (view.GetItemPosition(childPidl, out var point) != SOk)
            {
                notes.Add($"第 {index} 项 GetItemPosition 失败。");
                return (false, 0, 0);
            }

            return (true, point.X, point.Y);
        }
        finally
        {
            Marshal.FreeCoTaskMem(absolutePidl);
        }
    }

    public void Dispose()
    {
        // 每次 Probe 重新获取视图，不长期持有 COM 视图引用。
    }
}
