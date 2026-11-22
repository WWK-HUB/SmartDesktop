using System.Diagnostics;
using System.Runtime.InteropServices;
using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows.Interop;

namespace SmartDesktop.Shell.Windows;

/// <summary>
/// 只读 Shell 探针：IShellWindows → IShellBrowser → IShellView → IFolderView(2)，
/// 项枚举走 IShellFolder::EnumObjects + IFolderView::GetItemPosition。
/// 只调用读取方法；任何写入方法（SelectAndPositionItems 等）都不在此类型中出现。
/// </summary>
internal sealed class ComDesktopProbe : IDesktopProbe
{
    private const int SOk = 0;
    private const int ErrorNotFound = unchecked((int)0x80070490);

    public ProbeResult Probe() => ProbeWithMetadata(false);

    internal ProbeResult ProbeWithMetadata(bool paths)
    {
        try
        {
            return ProbeCore(paths);
        }
        catch (ProbeUnavailableException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // 例如受限令牌下激活 ShellWindows 会抛 UnauthorizedAccessException(E_ACCESSDENIED)，
            // 必须转成可解释的扫描失败，不能让 UI 线程看到未处理异常。
            throw new ProbeUnavailableException(ProbeStage.View, ex.HResult, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    private static ProbeResult ProbeCore(bool paths)
    {
        var notes = new List<string>();
        var view = OpenDesktopView(out var shellView, out var hwnd);

        var count = ReadItemCount(view);
        var flags = ReadFlags(shellView, view, notes, out var flagsKnown);
        var (spacingX, spacingY, spacingFromView) = ReadSpacing(view, notes);
        var environment = ReadEnvironment(hwnd, flags, flagsKnown, spacingX, spacingY, spacingFromView);
        var (items, notInView) = ReadItems(view, count, notes, paths);

        if (notInView > 0)
        {
            notes.Add($"{notInView} 个桌面文件夹子项不在当前视图中，已排除（不计入扫描结果）。");
        }

        if (items.Length != count)
        {
            notes.Add($"SCAN_INCOMPLETE: 视图报告 {count} 项，实际取到位置 {items.Length} 项。");
        }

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

        var shellViewObject = TakeInterface<IShellView>(viewPointer);
        shellView = shellViewObject;
        return shellViewObject as IFolderView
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

        // GetItemPosition 返回视图坐标（物理像素）。只有 DPI 不感知的进程才会从
        // GetClientRect 拿到被系统缩放的逻辑像素，此时须按 dpi/96 换算回物理像素；
        // System DPI Aware 与 Per-Monitor Aware 拿到的本身就是物理像素，不能再乘一遍，
        // 否则 125% 缩放下会把 1024x768 放大成 1280x960，与 Shell 窗口尺寸对不上。
        if (hwnd != IntPtr.Zero && NativeMethods.GetClientRect(hwnd, out var client) &&
            client.Right - client.Left > 0 && client.Bottom - client.Top > 0)
        {
            var scale = DpiScale((int)dpi, ReadDpiAwareness());
            screenWidth = (int)Math.Round((client.Right - client.Left) * scale);
            screenHeight = (int)Math.Round((client.Bottom - client.Top) * scale);
        }

        var (sessionId, version) = ReadSession(hwnd);
        var autoArrange = (flags & ShellConstants.FwfAutoArrange) != 0;
        var iconsVisible = !flagsKnown || (flags & ShellConstants.FwfNoIcons) == 0;

        return new ProbeEnvironment(monitorCount, screenWidth, screenHeight, workWidth, workHeight,
            (int)dpi, (int)dpi, sessionId, version, autoArrange, iconsVisible, flagsKnown, spacingX, spacingY,
            spacingFromView);
    }

    /// <summary>
    /// 只有 DPI 不感知（DpiAwarenessUnaware）的进程，GetClientRect/GetMonitorInfo 返回的才是
    /// 被系统按 dpi/96 缩放过的逻辑像素；System DPI Aware 与 Per-Monitor Aware 拿到物理像素。
    /// 曾把 System Aware 也当成逻辑像素，导致 125% 缩放下屏幕尺寸被放大 1.25 倍。
    /// </summary>
    internal static double DpiScale(int dpi, int awareness)
    {
        if (dpi <= 96)
        {
            return 1.0;
        }

        return awareness == NativeMethods.DpiAwarenessUnaware ? dpi / 96.0 : 1.0;
    }

    private static int ReadDpiAwareness()
    {
        try
        {
            var context = NativeMethods.GetThreadDpiAwarenessContext();
            return NativeMethods.GetAwarenessFromDpiAwarenessContext(context);
        }
        catch (EntryPointNotFoundException)
        {
            // Windows 10 1607 之前的系统没有该 API，退回按逻辑像素处理。
            return NativeMethods.DpiAwarenessUnaware;
        }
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

    /// <summary>
    /// 桌面视图的 IFolderView::Item 在本机返回 S_OK + 空指针，因此改为：
    /// IShellFolder::EnumObjects 取子 PIDL → SHCreateItemWithParent 取身份/属性
    /// → IFolderView::GetItemPosition 用子 PIDL 读像素位置；不在视图里的子项直接排除。
    /// </summary>
    private static (ProbeItem[] Items, int NotInView) ReadItems(IFolderView view, int viewCount, List<string> notes, bool paths)
    {
        var folderIid = ShellFolderGuids.ShellFolder;
        var hr = view.GetFolder(ref folderIid, out var folderPointer);
        if (hr != SOk || folderPointer == IntPtr.Zero)
        {
            throw new ProbeUnavailableException(ProbeStage.Enumeration, hr, "IFolderView::GetFolder 失败。");
        }

        var folder = TakeInterface<IShellFolder>(folderPointer);

        var desktopId = ShellFolderGuids.DesktopFolderId;
        hr = ShellFolderNative.SHGetKnownFolderIDList(ref desktopId, 0, IntPtr.Zero, out var desktopPidl);
        if (hr != SOk || desktopPidl == IntPtr.Zero)
        {
            throw new ProbeUnavailableException(ProbeStage.Enumeration, hr, "SHGetKnownFolderIDList(Desktop) 失败。");
        }

        var items = new List<ProbeItem>(viewCount);
        var notInView = 0;
        try
        {
            hr = folder.EnumObjects(IntPtr.Zero,
                ShellFolderConstants.ShtcnfFolders | ShellFolderConstants.ShtcnfNonFolders, out var enumPointer);
            if (hr != SOk || enumPointer == IntPtr.Zero)
            {
                throw new ProbeUnavailableException(ProbeStage.Enumeration, hr, "IShellFolder::EnumObjects 失败。");
            }

            var enumerator = TakeInterface<IEnumIDList>(enumPointer);
            while (enumerator.Next(1, out var childPidl, out var fetched) == SOk && fetched == 1 &&
                   childPidl != IntPtr.Zero)
            {
                try
                {
                    var item = ReadItem(view, folder, desktopPidl, childPidl, items.Count + notInView, notes, paths);
                    if (item.PositionKnown)
                    {
                        items.Add(item);
                    }
                    else
                    {
                        notInView++;
                    }
                }
                finally
                {
                    Marshal.FreeCoTaskMem(childPidl);
                }
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(desktopPidl);
        }

        return (items.ToArray(), notInView);
    }

    private static ProbeItem ReadItem(IFolderView view, IShellFolder folder, IntPtr desktopPidl, IntPtr childPidl,
        int index, List<string> notes, bool paths)
    {
        string key = string.Empty;
        string displayName = string.Empty;
        string? fileSystemPath = null;
        var attributes = 0u;

        var iid = ShellGuids.ShellItem;
        if (ShellFolderNative.SHCreateItemWithParent(desktopPidl, folder, childPidl, ref iid, out var itemPointer) == SOk &&
            itemPointer != IntPtr.Zero)
        {
            var item = TakeInterface<IShellItem>(itemPointer);
            key = ReadDisplayName(item, ShellConstants.SigdnDesktopAbsoluteParsing);
            displayName = ReadDisplayName(item, ShellConstants.SigdnNormalDisplay);
            if (paths)
                fileSystemPath = DesktopPathReader.FileSystemPathOrNull(ReadDisplayName(item, 0x80058000)); // SIGDN_FILESYSPATH
            item.GetAttributes(ShellConstants.SfgaoFolder | ShellConstants.SfgaoLink, out attributes);
        }
        else
        {
            notes.Add($"第 {index} 项 SHCreateItemWithParent 失败。");
        }

        if (string.IsNullOrEmpty(displayName))
        {
            displayName = string.IsNullOrEmpty(key) ? $"#{index}" : key;
        }

        var (kind, movable) = Classify(key, attributes);

        var positionHr = view.GetItemPosition(childPidl, out var point);
        var positionKnown = positionHr == SOk;
        // ERROR_NOT_FOUND 表示该子项不在视图里（例如桌面文件夹中的虚拟项），属正常排除。
        if (!positionKnown && positionHr != ErrorNotFound)
        {
            notes.Add($"第 {index} 项 GetItemPosition 失败（0x{positionHr:X8}）。");
        }

        return new ProbeItem(key, displayName, kind, movable, positionKnown, point.X, point.Y,
            fileSystemPath, positionKnown && kind == ItemKind.Shortcut ? DesktopPathReader.ReadTarget(fileSystemPath) : null);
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

    public void Dispose()
    {
        // 每次 Probe 重新获取视图，不长期持有 COM 视图引用。
    }
}
