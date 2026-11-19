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

/// <summary>受控写入：只做「批量 API + 逐项回读」，不负责审批/快照/环境校验。</summary>
internal interface IShellWriter
{
    ShellWriteOutcome Write(LayoutPlan plan, DesktopSnapshot source, WriteAttempt attempt);
}

/// <summary>
/// 真实写入实现：按 32 项一批调用 IFolderView::SelectAndPositionItems（批间失败隔离），
/// 每批之后逐项 GetItemPosition 回读，按半格容差判定；未变化项跳过但仍逐项报告。
/// </summary>
internal sealed class ComShellWriter : IShellWriter
{
    private const int SOk = 0;
    private const uint SvsiPositionItem = 0x00000080; // SVSI_POSITIONITEM

    public ShellWriteOutcome Write(LayoutPlan plan, DesktopSnapshot source, WriteAttempt attempt)
    {
        IFolderView? view = null;
        IShellFolder? folder = null;
        IntPtr desktopPidl = IntPtr.Zero;
        Dictionary<string, IntPtr>? pidls = null;
        try
        {
            view = OpenDesktopView();
            (folder, desktopPidl) = OpenFolder(view);
            pidls = EnumerateChildPidls(folder, desktopPidl);
            return WriteCore(view, source, plan, pidls, attempt);
        }
        finally
        {
            if (pidls is not null)
            {
                foreach (var pidl in pidls.Values)
                {
                    Marshal.FreeCoTaskMem(pidl);
                }
            }

            if (desktopPidl != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(desktopPidl);
            }

            Release(folder);
            Release(view);
        }
    }

    private static ShellWriteOutcome WriteCore(IFolderView view, DesktopSnapshot source, LayoutPlan plan,
        Dictionary<string, IntPtr> pidls, WriteAttempt attempt)
    {
        var grid = source.Grid;
        var writePlan = ShellWritePlan.Create(plan, source, pidls);
        var results = new List<ShellWriteItemResult>(writePlan.Prefilled);

        if (writePlan.HasMissing || writePlan.Moving.Count == 0)
        {
            var status = writePlan.HasMissing ? ExecutionStatus.Failed : ExecutionStatus.Ok;
            var ordered = ShellWritePlan.Order(plan, results);
            return new ShellWriteOutcome(false, status, ordered,
                status == ExecutionStatus.Failed ? ErrorCodes.ShellWriteFailed : null,
                status == ExecutionStatus.Failed ? "目标图标在桌面上找不到，未发出任何写入。" : "没有需要移动的图标。");
        }

        var pointSize = Marshal.SizeOf<NativePoint>();
        var aborted = false;
        foreach (var batch in ShellWritePlan.Chunk(writePlan.Moving))
        {
            if (aborted)
            {
                // 前一批失败：不再尝试后续批次，剩余项如实报告为未执行。
                foreach (var item in batch)
                {
                    results.Add(new ShellWriteItemResult(item.ItemId, item.Target, null, ExecutionStatus.Failed,
                        ErrorCodes.ShellWriteFailed));
                }

                continue;
            }

            var pidlArray = Marshal.AllocHGlobal(IntPtr.Size * batch.Length);
            var pointArray = Marshal.AllocHGlobal(pointSize * batch.Length);
            try
            {
                for (var index = 0; index < batch.Length; index++)
                {
                    Marshal.WriteIntPtr(pidlArray, index * IntPtr.Size, batch[index].Pidl);
                    var point = TargetPixel(grid, batch[index].Target);
                    Marshal.StructureToPtr(point, pointArray + index * pointSize, false);
                }

                // 从这一行起写入调用就算「已发出」：之后失败只能按结果未知处理。
                attempt.MarkSent();
                var hr = view.SelectAndPositionItems((uint)batch.Length, pidlArray, pointArray, SvsiPositionItem);
                foreach (var item in batch)
                {
                    var readback = Readback(view, grid, item);
                    results.Add(readback);
                    if (readback.Status != ExecutionStatus.Ok) aborted = true;
                }

                if (hr != SOk)
                {
                    aborted = true;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(pidlArray);
                Marshal.FreeHGlobal(pointArray);
            }
        }

        var orderedResults = ShellWritePlan.Order(plan, results);
        var okCount = orderedResults.Count(item => item.Status == ExecutionStatus.Ok);
        var status2 = okCount == orderedResults.Length ? ExecutionStatus.Ok
            : okCount == 0 ? ExecutionStatus.Failed
            : ExecutionStatus.Partial;
        return new ShellWriteOutcome(true, status2, orderedResults,
            status2 == ExecutionStatus.Ok ? null : ErrorCodes.ShellWriteFailed,
            status2 == ExecutionStatus.Ok ? null : "部分或全部图标未能按计划移动，详见逐项结果。");
    }

    private static ShellWriteItemResult Readback(IFolderView view, DesktopGrid grid, PlannedMove move)
    {
        if (view.GetItemPosition(move.Pidl, out var point) != SOk)
        {
            return new ShellWriteItemResult(move.ItemId, move.Target, null, ExecutionStatus.Failed,
                ErrorCodes.ShellWriteFailed);
        }

        var originX = grid.Origin?.X ?? 0;
        var originY = grid.Origin?.Y ?? 0;
        var actual = new Cell(
            (int)Math.Round((point.X - originX) / (double)grid.SpacingX),
            (int)Math.Round((point.Y - originY) / (double)grid.SpacingY));

        var targetPixel = TargetPixel(grid, move.Target);
        var withinTolerance = Math.Abs(point.X - targetPixel.X) <= grid.SpacingX / 2 &&
                              Math.Abs(point.Y - targetPixel.Y) <= grid.SpacingY / 2;
        var status = actual == move.Target && withinTolerance ? ExecutionStatus.Ok : ExecutionStatus.Failed;
        return new ShellWriteItemResult(move.ItemId, move.Target, actual, status,
            status == ExecutionStatus.Ok ? null : ErrorCodes.ShellWriteFailed);
    }

    private static NativePoint TargetPixel(DesktopGrid grid, Cell cell)
    {
        var originX = grid.Origin?.X ?? 0;
        var originY = grid.Origin?.Y ?? 0;
        return new NativePoint
        {
            X = checked(originX + cell.Col * grid.SpacingX),
            Y = checked(originY + cell.Row * grid.SpacingY)
        };
    }

    private static void Release(object? instance)
    {
        if (instance is null)
        {
            return;
        }

        try
        {
            if (Marshal.IsComObject(instance))
            {
                Marshal.ReleaseComObject(instance);
            }
        }
        catch (ArgumentException)
        {
            // 已释放或不是 RCW：忽略。
        }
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
        var ambiguous = new HashSet<string>(StringComparer.Ordinal);
        var hr = folder.EnumObjects(IntPtr.Zero,
            ShellFolderConstants.ShtcnfFolders | ShellFolderConstants.ShtcnfNonFolders, out var enumPointer);
        if (hr != SOk || enumPointer == IntPtr.Zero)
        {
            throw new ProbeUnavailableException(ProbeStage.Enumeration, hr, "IShellFolder::EnumObjects 失败。");
        }

        var enumerator = (IEnumIDList)Marshal.GetObjectForIUnknown(enumPointer);
        Marshal.Release(enumPointer);
        try
        {
            while (enumerator.Next(1, out var childPidl, out var fetched) == SOk && fetched == 1 &&
                   childPidl != IntPtr.Zero)
            {
                var key = ReadKey(folder, desktopPidl, childPidl);
                if (string.IsNullOrEmpty(key) || ambiguous.Contains(key))
                    Marshal.FreeCoTaskMem(childPidl);
                else if (!pidls.TryAdd(key, childPidl))
                {
                    ambiguous.Add(key);
                    Marshal.FreeCoTaskMem(pidls[key]);
                    pidls.Remove(key);
                    Marshal.FreeCoTaskMem(childPidl);
                }
            }
        }
        finally
        {
            Release(enumerator);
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
        try
        {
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
        finally
        {
            Release(item);
        }
    }
}
