using System.Runtime.InteropServices;
using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows.Interop;

namespace SmartDesktop.Shell.Windows;

/// <summary>单个目标图标的写入结果（写入后立即回读）。</summary>
internal sealed record ShellWriteItemResult(
    string ItemId,
    Cell TargetCell,
    Cell? ActualCell,
    ExecutionStatus Status,
    string? ErrorCode);

/// <summary>
/// 一次写入调用的结果。Sent=false 表示写入调用尚未发出（调用方按失败返回，不需要锁会话）；
/// Sent=true 且 Status=Unknown 表示调用已发出但结果不可知（必须锁住会话，不允许并发新写入）。
/// </summary>
internal sealed record ShellWriteOutcome(
    bool Sent,
    ExecutionStatus Status,
    ShellWriteItemResult[] Items,
    string? FailureCode,
    string? FailureMessage);

/// <summary>受控写入：只做「调用一次批量 API + 逐项回读」，不负责审批/快照/环境校验。</summary>
internal interface IShellWriter
{
    ShellWriteOutcome Write(LayoutPlan plan, DesktopSnapshot source);
}

/// <summary>
/// 真实写入实现：对桌面视图调用一次 IFolderView::SelectAndPositionItems，
/// 然后逐项用 GetItemPosition 回读并与目标格点比较（按半格容差判定）。
/// </summary>
internal sealed class ComShellWriter : IShellWriter
{
    private const int SOk = 0;
    private const uint SvsiPositionItem = 0x00000080; // SVSI_POSITIONITEM

    public ShellWriteOutcome Write(LayoutPlan plan, DesktopSnapshot source)
    {
        var view = OpenDesktopView();
        var (folder, desktopPidl) = OpenFolder(view);
        Dictionary<string, IntPtr> pidls;
        try
        {
            pidls = EnumerateChildPidls(folder, desktopPidl);
        }
        catch
        {
            Marshal.FreeCoTaskMem(desktopPidl);
            throw;
        }

        try
        {
            return WriteCore(view, source, plan, pidls);
        }
        finally
        {
            foreach (var pidl in pidls.Values)
            {
                Marshal.FreeCoTaskMem(pidl);
            }

            Marshal.FreeCoTaskMem(desktopPidl);
        }
    }

    private static ShellWriteOutcome WriteCore(IFolderView view, DesktopSnapshot source, LayoutPlan plan,
        Dictionary<string, IntPtr> pidls)
    {
        var grid = source.Grid;
        var moving = plan.TargetCells
            .Select(target => new
            {
                Target = target,
                Source = source.Items.FirstOrDefault(item => item.ItemId == target.ItemId)
            })
            .Where(pair => pair.Source is not null && pair.Source.CurrentCell != pair.Target.Cell)
            .ToArray();

        if (moving.Length == 0)
        {
            return new ShellWriteOutcome(false, ExecutionStatus.Ok, [], null, "没有需要移动的图标。");
        }

        var missing = new List<ShellWriteItemResult>();
        var pending = new List<(string ItemId, Cell Cell, IntPtr Pidl)>();
        foreach (var pair in moving)
        {
            var key = pair.Source!.PersistentKey;
            if (string.IsNullOrEmpty(key) || !pidls.TryGetValue(key, out var pidl) || pidl == IntPtr.Zero)
            {
                missing.Add(new ShellWriteItemResult(pair.Target.ItemId, pair.Target.Cell, null,
                    ExecutionStatus.Failed, ErrorCodes.ShellWriteFailed));
                continue;
            }

            pending.Add((pair.Target.ItemId, pair.Target.Cell, pidl));
        }

        if (pending.Count == 0)
        {
            return new ShellWriteOutcome(false, ExecutionStatus.Failed, missing.ToArray(),
                ErrorCodes.ShellWriteFailed, "目标图标在桌面上找不到，未发出任何写入。");
        }

        var pointSize = Marshal.SizeOf<NativePoint>();
        var pidlArray = Marshal.AllocHGlobal(IntPtr.Size * pending.Count);
        var pointArray = Marshal.AllocHGlobal(pointSize * pending.Count);
        try
        {
            for (var index = 0; index < pending.Count; index++)
            {
                Marshal.WriteIntPtr(pidlArray, index * IntPtr.Size, pending[index].Pidl);
                var point = TargetPixel(grid, pending[index].Cell);
                Marshal.StructureToPtr(point, pointArray + index * pointSize, false);
            }

            var hr = view.SelectAndPositionItems((uint)pending.Count, pidlArray, pointArray, SvsiPositionItem);
            var results = pending.Select(item => Readback(view, grid, item.ItemId, item.Cell, item.Pidl)).ToArray();
            var all = missing.Concat(results).ToArray();

            if (hr != SOk)
            {
                // 调用已发出但返回失败：桌面可能已经变了，逐项回读决定 partial/failed。
                var moved = results.Count(item => item.Status == ExecutionStatus.Ok);
                return new ShellWriteOutcome(true,
                    moved > 0 ? ExecutionStatus.Partial : ExecutionStatus.Failed,
                    all, ErrorCodes.ShellWriteFailed, $"SelectAndPositionItems 返回 0x{hr:X8}。");
            }

            var okCount = results.Count(item => item.Status == ExecutionStatus.Ok);
            var status = okCount == results.Length ? ExecutionStatus.Ok
                : okCount == 0 ? ExecutionStatus.Failed
                : ExecutionStatus.Partial;
            return new ShellWriteOutcome(true, status, all, null, null);
        }
        finally
        {
            Marshal.FreeHGlobal(pidlArray);
            Marshal.FreeHGlobal(pointArray);
        }
    }

    private static ShellWriteItemResult Readback(IFolderView view, DesktopGrid grid, string itemId, Cell target,
        IntPtr pidl)
    {
        if (view.GetItemPosition(pidl, out var point) != SOk)
        {
            return new ShellWriteItemResult(itemId, target, null, ExecutionStatus.Failed, ErrorCodes.ShellWriteFailed);
        }

        var originX = grid.Origin?.X ?? 0;
        var originY = grid.Origin?.Y ?? 0;
        var actual = new Cell(
            (int)Math.Round((point.X - originX) / (double)grid.SpacingX),
            (int)Math.Round((point.Y - originY) / (double)grid.SpacingY));

        // 容差半个格：像素偏差超过半格才判失败。
        var targetPixel = TargetPixel(grid, target);
        var withinTolerance = Math.Abs(point.X - targetPixel.X) <= grid.SpacingX / 2 &&
                              Math.Abs(point.Y - targetPixel.Y) <= grid.SpacingY / 2;
        var status = actual == target && withinTolerance ? ExecutionStatus.Ok : ExecutionStatus.Failed;
        return new ShellWriteItemResult(itemId, target, actual, status,
            status == ExecutionStatus.Ok ? null : ErrorCodes.ShellWriteFailed);
    }

    private static NativePoint TargetPixel(DesktopGrid grid, Cell cell)
    {
        var originX = grid.Origin?.X ?? 0;
        var originY = grid.Origin?.Y ?? 0;
        return new NativePoint
        {
            X = originX + cell.Col * grid.SpacingX,
            Y = originY + cell.Row * grid.SpacingY
        };
    }

    private static IFolderView OpenDesktopView()
    {
        var windows = (IShellWindows)(object)new ShellWindowsClass();
        object location = ShellConstants.CsvDeskTop;
        object root = null!;
        var hr = windows.FindWindowSW(ref location, ref root, ShellConstants.SwcDesktop, out _,
            ShellConstants.SwfoNeedDispatch, out var dispatch);
        if (hr != SOk || dispatch is null)
        {
            throw new ProbeUnavailableException(ProbeStage.Tab, hr, "FindWindowSW 未返回桌面视图。");
        }

        var provider = dispatch as IServiceProviderNative
            ?? throw new ProbeUnavailableException(ProbeStage.Tab, 0, "桌面视图未实现 IServiceProvider。");
        var service = ShellGuids.TopLevelBrowser;
        var iid = ShellGuids.ShellBrowser;
        hr = provider.QueryService(ref service, ref iid, out var browserPointer);
        if (hr != SOk || browserPointer == IntPtr.Zero)
        {
            throw new ProbeUnavailableException(ProbeStage.Tab, hr, "QueryService(SID_STopLevelBrowser) 失败。");
        }

        var browser = (IShellBrowser)Marshal.GetObjectForIUnknown(browserPointer);
        Marshal.Release(browserPointer);
        hr = browser.QueryActiveShellView(out var viewPointer);
        if (hr != SOk || viewPointer == IntPtr.Zero)
        {
            throw new ProbeUnavailableException(ProbeStage.Tab, hr, "QueryActiveShellView 未返回视图。");
        }

        var shellView = (IShellView)Marshal.GetObjectForIUnknown(viewPointer);
        Marshal.Release(viewPointer);
        return shellView as IFolderView
            ?? throw new ProbeUnavailableException(ProbeStage.View, 0, "视图未实现 IFolderView。");
    }

    private static (IShellFolder Folder, IntPtr DesktopPidl) OpenFolder(IFolderView view)
    {
        var folderIid = ShellFolderGuids.ShellFolder;
        var hr = view.GetFolder(ref folderIid, out var folderPointer);
        if (hr != SOk || folderPointer == IntPtr.Zero)
        {
            throw new ProbeUnavailableException(ProbeStage.Enumeration, hr, "IFolderView::GetFolder 失败。");
        }

        var folder = (IShellFolder)Marshal.GetObjectForIUnknown(folderPointer);
        Marshal.Release(folderPointer);
        var desktopId = ShellFolderGuids.DesktopFolderId;
        hr = ShellFolderNative.SHGetKnownFolderIDList(ref desktopId, 0, IntPtr.Zero, out var desktopPidl);
        if (hr != SOk || desktopPidl == IntPtr.Zero)
        {
            throw new ProbeUnavailableException(ProbeStage.Enumeration, hr, "SHGetKnownFolderIDList(Desktop) 失败。");
        }

        return (folder, desktopPidl);
    }

    private static Dictionary<string, IntPtr> EnumerateChildPidls(IShellFolder folder, IntPtr desktopPidl)
    {
        var pidls = new Dictionary<string, IntPtr>(StringComparer.Ordinal);
        var hr = folder.EnumObjects(IntPtr.Zero,
            ShellFolderConstants.ShtcnfFolders | ShellFolderConstants.ShtcnfNonFolders, out var enumPointer);
        if (hr != SOk || enumPointer == IntPtr.Zero)
        {
            throw new ProbeUnavailableException(ProbeStage.Enumeration, hr, "IShellFolder::EnumObjects 失败。");
        }

        var enumerator = (IEnumIDList)Marshal.GetObjectForIUnknown(enumPointer);
        Marshal.Release(enumPointer);
        while (enumerator.Next(1, out var childPidl, out var fetched) == SOk && fetched == 1 &&
               childPidl != IntPtr.Zero)
        {
            var key = ReadKey(folder, desktopPidl, childPidl);
            if (string.IsNullOrEmpty(key) || !pidls.TryAdd(key, childPidl))
            {
                Marshal.FreeCoTaskMem(childPidl);
            }
        }

        return pidls;
    }

    private static string ReadKey(IShellFolder folder, IntPtr desktopPidl, IntPtr childPidl)
    {
        var iid = ShellGuids.ShellItem;
        if (ShellFolderNative.SHCreateItemWithParent(desktopPidl, folder, childPidl, ref iid, out var itemPointer) != SOk ||
            itemPointer == IntPtr.Zero)
        {
            return string.Empty;
        }

        var item = (IShellItem)Marshal.GetObjectForIUnknown(itemPointer);
        Marshal.Release(itemPointer);
        if (item.GetDisplayName(ShellConstants.SigdnDesktopAbsoluteParsing, out var namePointer) != SOk ||
            namePointer == IntPtr.Zero)
        {
            return string.Empty;
        }

        try
        {
            return Marshal.PtrToStringUni(namePointer) ?? string.Empty;
        }
        finally
        {
            Marshal.FreeCoTaskMem(namePointer);
        }
    }
}
