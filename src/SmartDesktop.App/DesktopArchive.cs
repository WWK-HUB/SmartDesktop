using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using SmartDesktop.Application;

namespace SmartDesktop.App;

internal sealed class DesktopArchive(DesktopPanelStore store, string? desktop, string? root, string? sharedDesktop = null)
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private DesktopPanelState _state = new(1, []);

    internal IReadOnlyList<ArchivedDesktopItem> Items => _state.Archive ?? [];

    internal bool IsOnDesktop(string path) => IsDirectChild(path, desktop);
    internal bool IsOnSharedDesktop(string path) => IsDirectChild(path, sharedDesktop);

    internal static string? UserDesktop => DesktopPanelStore.LocalPath(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));

    internal static string? SharedDesktop => DesktopPanelStore.LocalPath(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));

    internal static string? StorageDirectory(string? settings, string? desktop)
    {
        if (settings is null || desktop is null) return null;
        if (Paths.Equals(Path.GetPathRoot(settings), Path.GetPathRoot(desktop)) &&
            !Paths.Equals(settings, desktop) && !settings.StartsWith(desktop + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return Path.Combine(settings, "desktop-archive");
        if (Path.GetDirectoryName(desktop) is not { } parent) return null;
        var sibling = Path.Combine(parent, "SmartDesktop 收纳");
        return Paths.Equals(desktop, sibling) ? Path.Combine(parent, "SmartDesktop 收纳数据") : sibling;
    }

    internal static bool IsDirectChild(string path, string? desktop) => desktop is not null &&
        DesktopPanelStore.LocalPath(path) is { } full &&
        Paths.Equals(Path.GetDirectoryName(full), desktop);

    internal DesktopPanel[] Load()
    {
        _state = store.Read();
        if (_state.Pending is { } pending)
        {
            Undo(pending, pending.Items.Length);
            SaveState(_state with { Pending = null });
        }
        return _state.Panels;
    }

    internal ArchivedDesktopItem[] Prepare(IEnumerable<AiPanelItem> items) =>
        Prepare(items.Where(item => item.Archive).Select(item => item.Path));

    internal ArchivedDesktopItem[] Prepare(IEnumerable<string> paths)
    {
        var batch = root is null ? null : Path.Combine(root, Guid.NewGuid().ToString("N"));
        return paths.Select(path => batch is not null && IsOnDesktop(path) && !IsOnSharedDesktop(path)
            ? new ArchivedDesktopItem(path, Path.Combine(batch, Path.GetFileName(path)))
            : throw new IOException("桌面或收纳目录已变化。请重新生成方案。")).ToArray();
    }

    /// <summary>收纳记录按原始路径索引，供候选收集与「已在分区」筛选使用。</summary>
    internal AiCandidateArchive[] Candidates() =>
        [.. Items.Select(item => new AiCandidateArchive(item.OriginalPath, item.StoredPath))];

    internal void Save(DesktopPanel[] panels)
    {
        EnsureReady();
        SaveState(_state with { Panels = panels });
    }

    internal void Apply(DesktopPanel[] panels, ArchivedDesktopItem[] archived)
    {
        if (archived.Length == 0) { Save(panels); return; }
        Transition(panels, [.. Items, .. archived], new(false, archived));
    }

    internal void Restore(DesktopPanel[] panels, ArchivedDesktopItem[] returning)
    {
        if (returning.Length == 0 || returning.Any(item => !Items.Contains(item)))
            throw new IOException("收纳记录已变化，请重新选择。");
        var selected = returning.ToHashSet();
        Transition(panels, [.. Items.Where(item => !selected.Contains(item))], new(true, returning));
    }

    /// <summary>取消全部分区：把收纳中的每一项都放回个人桌面，收纳记录随之清空。</summary>
    internal void RestoreAll(DesktopPanel[] panels)
    {
        if (Items.Count == 0) { Save(panels); return; }
        Transition(panels, [], new(true, [.. Items]));
    }

    private void Transition(DesktopPanel[] panels, ArchivedDesktopItem[] archive, DesktopArchiveTransaction pending)
    {
        EnsureReady();
        if (pending.Items.Select(item => Direction(pending, item).To).Distinct(Paths).Count() != pending.Items.Length)
            throw new IOException("所选项目会恢复到同一个路径。请一次只选其中一个。");
        var old = _state;
        foreach (var item in pending.Items)
        {
            ValidatePaths(item);
            var (from, to) = Direction(pending, item);
            RequireAvailable(from, to);
        }
        SaveState(old with { Pending = pending });
        var moved = 0;
        try
        {
            foreach (var item in pending.Items)
            {
                var (from, to) = Direction(pending, item);
                if (!pending.Returning)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    ValidatePaths(item);
                }
                RequireAvailable(from, to);
                Move(from, to);
                moved++;
            }
            SaveState(old with { Panels = panels, Archive = archive });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            try
            {
                Undo(pending, moved);
                SaveState(old);
            }
            catch (Exception recovery) when (recovery is IOException or UnauthorizedAccessException or Win32Exception)
            {
                throw new IOException("搬移中断且暂时无法恢复。请关闭正在占用项目的程序后重启 SmartDesktop。", recovery);
            }
            throw;
        }
    }

    private void Undo(DesktopArchiveTransaction operation, int count)
    {
        for (var index = count - 1; index >= 0; index--)
        {
            var item = operation.Items[index];
            ValidatePaths(item);
            var (from, to) = Direction(operation, item);
            var original = Attributes(from);
            var destination = Attributes(to);
            if (original is not null && destination is null) continue;
            RequireAvailable(to, from);
            Move(to, from);
        }
    }

    private void ValidatePaths(ArchivedDesktopItem item)
    {
        var folder = Path.GetDirectoryName(item.StoredPath);
        var settings = store.DataRoot;
        if (root is null || !IsDirectChild(item.OriginalPath, desktop) || folder is null ||
            !Paths.Equals(Path.GetDirectoryName(folder), root) ||
            !Guid.TryParseExact(Path.GetFileName(folder), "N", out _) ||
            !Paths.Equals(Path.GetFileName(item.OriginalPath), Path.GetFileName(item.StoredPath)) ||
            (settings is not null && (Paths.Equals(settings, item.OriginalPath) ||
                settings.StartsWith(item.OriginalPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) ||
            IsReparsePoint(root) || IsReparsePoint(folder))
            throw new IOException("收纳路径已变化，暂时无法安全搬移。");
    }

    private static (string From, string To) Direction(DesktopArchiveTransaction operation, ArchivedDesktopItem item) =>
        operation.Returning ? (item.StoredPath, item.OriginalPath) : (item.OriginalPath, item.StoredPath);

    private static FileAttributes? Attributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static bool IsReparsePoint(string path) => Attributes(path)?.HasFlag(FileAttributes.ReparsePoint) == true;

    private static void RequireAvailable(string from, string to)
    {
        var source = Attributes(from);
        if (source is null || source.Value.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException($"无法搬移「{Path.GetFileName(from)}」。项目已移动或属于链接、在线占位文件。");
        if (Attributes(to) is not null)
            throw new IOException($"目标位置已有「{Path.GetFileName(to)}」。请处理同名项目后重试。");
    }

    private void EnsureReady()
    {
        if (_state.Pending is not null)
            throw new IOException("上一次搬移需要恢复。请重启 SmartDesktop。");
    }

    private void SaveState(DesktopPanelState state)
    {
        store.SaveState(state);
        _state = state;
    }

    private static void Move(string from, string to)
    {
        // No replace or copy flag. A rename across volumes must fail without changing either entry.
        if (!MoveFileEx(@"\\?\" + from, @"\\?\" + to, 0))
            throw new IOException($"无法搬移「{Path.GetFileName(from)}」。请检查访问权限或关闭占用项目的程序。",
                new Win32Exception(Marshal.GetLastPInvokeError()));
    }

    [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileEx(string existing, string destination, uint flags);
}
