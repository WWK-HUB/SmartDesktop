using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using SmartDesktop.Application;

namespace SmartDesktop.App;

internal sealed class DesktopArchive(DesktopPanelStore store, string? desktop, string? root, string? sharedDesktop = null,
    Action<string, string>? moveWithPermission = null)
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    internal const string RunningAppNotice = "这是 SmartDesktop 正在使用的程序或文件夹，需保留在原位以便下次启动。";
    internal const string MissingIntakeRoot = "原收纳目录或其中的项目不可用。已保留已有记录，恢复原收纳目录后可继续收纳。";
    private DesktopPanelState _state = new(1, []);

    internal IReadOnlyList<ArchivedDesktopItem> Items => _state.Archive ?? [];
    internal bool IncludeSharedDesktop => _state.IncludeSharedDesktop;
    internal bool KeepBoardOpen => _state.KeepBoardOpen;
    internal bool KeepBoardOnTop => _state.KeepBoardOnTop;
    internal PartitionAppearance Appearance => _state.Appearance?.Normalize() ?? PartitionAppearance.Default;
    internal DesktopWidget[] Widgets => _state.Widgets ?? [];
    internal Guid[] BoardOrder => DesktopBoardOrder.Normalize(_state.BoardOrder, _state.Panels, Widgets);
    internal string? DataRoot => store.DataRoot;
    internal bool HasSharedRecovery => _state.Pending?.Items.Any(item => IsOnSharedDesktop(item.OriginalPath)) == true;

    internal bool IsOnDesktop(string path) => IsDirectChild(path, desktop);
    internal bool IsOnSharedDesktop(string path) => IsDirectChild(path, sharedDesktop);
    internal bool CanArchiveShared(string path) => IncludeSharedDesktop && IsOnSharedDesktop(path) &&
        SharedArchiveRoot is not null && IsShortcutFile(path);

    internal bool SupportsSharedDesktop => SharedArchiveRoot is not null;

    private string? SharedArchiveRoot => store.DataRoot is { } data && sharedDesktop is not null &&
        !Paths.Equals(data, sharedDesktop) && !data.StartsWith(sharedDesktop + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
        Paths.Equals(Path.GetPathRoot(data), Path.GetPathRoot(sharedDesktop)) ? Path.Combine(data, "shared-desktop-archive") : null;

    internal static bool IsShortcutFile(string path) => IsShortcutName(path) && File.Exists(path);

    private static bool IsShortcutName(string path) =>
        Paths.Equals(Path.GetExtension(path), ".lnk") || Paths.Equals(Path.GetExtension(path), ".url");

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

    internal static bool IsRunningAppPath(string path) => DesktopPanelStore.LocalPath(path) is { } full &&
        (Paths.Equals(full, Environment.ProcessPath) ||
            AppContext.BaseDirectory.StartsWith(
                Path.EndsInDirectorySeparator(full) ? full : full + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase));

    internal DesktopPanel[] Load(bool allowElevation = false)
    {
        _state = store.Read();
        if (_state.Pending is { } pending)
        {
            Undo(pending, pending.Items.Length, allowElevation);
            SaveState(_state with { Pending = null });
        }
        return _state.Panels;
    }

    internal ArchivedDesktopItem[] Prepare(IEnumerable<AiPanelItem> items) =>
        Prepare(items.Where(item => item.Archive).Select(item => item.Path));

    internal ArchivedDesktopItem[] Prepare(IEnumerable<string> paths)
    {
        return paths.Select(path =>
        {
            if (IsRunningAppPath(path)) throw new IOException(RunningAppNotice);
            var destination = IsOnSharedDesktop(path) ? CanArchiveShared(path) ? SharedArchiveRoot : null :
                IsOnDesktop(path) ? root : null;
            if (destination is null) throw new IOException("桌面或收纳设置已变化。请重新检查要收纳的项目。");
            return new ArchivedDesktopItem(path, Path.Combine(destination, Guid.NewGuid().ToString("N"), Path.GetFileName(path)));
        }).ToArray();
    }

    internal void SetIncludeSharedDesktop(bool enabled)
    {
        EnsureReady();
        if (enabled && !SupportsSharedDesktop) throw new IOException("公用桌面需要与本机数据目录位于同一磁盘。");
        SaveState(_state with { IncludeSharedDesktop = enabled });
    }

    internal void SetKeepBoardOpen(bool open)
    {
        EnsureReady();
        SaveState(_state with { KeepBoardOpen = open });
    }

    internal void SetKeepBoardOnTop(bool enabled)
    {
        EnsureReady();
        SaveState(_state with { KeepBoardOnTop = enabled });
    }

    internal void SetAppearance(PartitionAppearance appearance)
    {
        EnsureReady();
        SaveState(_state with { Appearance = appearance.Normalize() });
    }

    /// <summary>收纳记录按原始路径索引，供候选收集与「已在分区」筛选使用。</summary>
    internal AiCandidateArchive[] Candidates() =>
        [.. Items.Select(item => new AiCandidateArchive(item.OriginalPath, item.StoredPath))];

    internal void Save(DesktopPanel[] panels)
    {
        EnsureReady();
        SaveState(_state with { Panels = panels, BoardOrder = DesktopBoardOrder.WithPanels(_state, panels) });
    }

    internal DesktopPanel[] SaveBoard(DesktopWidget[] widgets, Guid[] requestedOrder)
    {
        EnsureReady();
        var order = DesktopBoardOrder.Normalize(requestedOrder, _state.Panels, widgets);
        var byId = _state.Panels.ToDictionary(panel => panel.Id);
        var panels = order.Where(byId.ContainsKey).Select(id => byId[id]).ToArray();
        SaveState(_state with { Widgets = widgets, BoardOrder = order, Panels = panels });
        return panels;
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

    /// <summary>取消全部分区：把收纳中的每一项放回原桌面，收纳记录随之清空。</summary>
    internal void RestoreAll(DesktopPanel[] panels)
    {
        if (Items.Count == 0) { Save(panels); return; }
        Transition(panels, [], new(true, [.. Items]));
    }

    private void Transition(DesktopPanel[] panels, ArchivedDesktopItem[] archive, DesktopArchiveTransaction pending)
    {
        EnsureReady();
        if (!pending.Returning)
        {
            foreach (var shared in pending.Items.Select(item => IsOnSharedDesktop(item.OriginalPath)).Distinct())
            {
                var destination = shared ? SharedArchiveRoot : root;
                var existing = Items.Where(item => IsOnSharedDesktop(item.OriginalPath) == shared).ToArray();
                if (existing.Length == 0) continue;
                if (destination is null || DesktopItemAvailability.Read(destination) is not { Available: true, Kind: DesktopItemKind.Folder } ||
                    existing.Any(item => !Paths.Equals(Path.GetDirectoryName(Path.GetDirectoryName(item.StoredPath)), destination)) ||
                    !existing.Any(item => DesktopItemAvailability.Read(item.StoredPath).Available))
                    throw new IOException(MissingIntakeRoot);
            }
        }
        if (pending.Items.Select(item => Direction(pending, item).To).Distinct(Paths).Count() != pending.Items.Length)
            throw new IOException("所选项目会恢复到同一个路径。请一次只选其中一个。");
        var old = _state;
        foreach (var item in pending.Items)
        {
            ValidatePaths(item);
            var (from, to) = Direction(pending, item);
            RequireAvailable(from, to, IsOnSharedDesktop(item.OriginalPath));
        }
        SaveState(old with { Pending = pending });
        var moved = 0;
        try
        {
            foreach (var item in pending.Items)
            {
                var (from, to) = Direction(pending, item);
                var shared = IsOnSharedDesktop(item.OriginalPath);
                if (!pending.Returning)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    ValidatePaths(item);
                }
                RequireAvailable(from, to, shared);
                Move(from, to, shared, allowElevation: true);
                moved++;
            }
            SaveState(old with { Panels = panels, Archive = archive, BoardOrder = DesktopBoardOrder.WithPanels(old, panels) });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            try
            {
                // Include an uncertain Shell move in recovery so a failed move cannot be forgotten.
                var affected = error is AmbiguousMoveException ? Math.Min(moved + 1, pending.Items.Length) : moved;
                Undo(pending, affected, allowElevation: true);
                SaveState(old);
            }
            catch (Exception recovery) when (recovery is IOException or UnauthorizedAccessException or Win32Exception)
            {
                throw new IOException("搬移中断且暂时无法恢复。请关闭正在占用项目的程序后重启 SmartDesktop。", recovery);
            }
            throw;
        }
    }

    private void Undo(DesktopArchiveTransaction operation, int count, bool allowElevation)
    {
        for (var index = count - 1; index >= 0; index--)
        {
            var item = operation.Items[index];
            ValidatePaths(item);
            var (from, to) = Direction(operation, item);
            var original = Attributes(from);
            var destination = Attributes(to);
            if (original is not null && destination is null) continue;
            var shared = IsOnSharedDesktop(item.OriginalPath);
            RequireAvailable(to, from, shared);
            Move(to, from, shared, allowElevation);
        }
    }

    private void ValidatePaths(ArchivedDesktopItem item)
    {
        var folder = Path.GetDirectoryName(item.StoredPath);
        var settings = store.DataRoot;
        var shared = IsOnSharedDesktop(item.OriginalPath);
        var parent = shared ? SharedArchiveRoot : root;
        if (parent is null || !(shared ? IsShortcutName(item.OriginalPath) && !IsReparsePoint(sharedDesktop!) : IsOnDesktop(item.OriginalPath)) ||
            folder is null || !Paths.Equals(Path.GetDirectoryName(folder), parent) ||
            !Guid.TryParseExact(Path.GetFileName(folder), "N", out _) ||
            !Paths.Equals(Path.GetFileName(item.OriginalPath), Path.GetFileName(item.StoredPath)) ||
            (settings is not null && (Paths.Equals(settings, item.OriginalPath) ||
                settings.StartsWith(item.OriginalPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) ||
            IsReparsePoint(parent) || IsReparsePoint(folder))
            throw new IOException("收纳路径已变化，暂时无法安全搬移。");
    }

    private static (string From, string To) Direction(DesktopArchiveTransaction operation, ArchivedDesktopItem item) =>
        operation.Returning ? (item.StoredPath, item.OriginalPath) : (item.OriginalPath, item.StoredPath);

    internal static FileAttributes? Attributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static bool IsReparsePoint(string path) => Attributes(path)?.HasFlag(FileAttributes.ReparsePoint) == true;

    private static void RequireAvailable(string from, string to, bool shortcutOnly)
    {
        var source = Attributes(from);
        if (source is null || source.Value.HasFlag(FileAttributes.ReparsePoint) ||
            (shortcutOnly && source.Value.HasFlag(FileAttributes.Directory)))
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

    private sealed class AmbiguousMoveException() : IOException("Windows 未能确认快捷方式的移动结果，收纳记录已保留。");

    private void Move(string from, string to, bool shared, bool allowElevation)
    {
        // No replace or copy flag. A rename across volumes must fail without changing either entry.
        if (MoveFileEx(@"\\?\" + from, @"\\?\" + to, 0)) return;
        var error = Marshal.GetLastPInvokeError();
        if (shared && allowElevation && moveWithPermission is not null && error is 5 or 1314)
        {
            RequireAvailable(from, to, shortcutOnly: true);
            try { moveWithPermission(from, to); }
            catch (IOException) when (Attributes(from) is not null && Attributes(to) is null) { throw; }
            catch (IOException) when (Attributes(from) is null && Attributes(to) is not null) { return; }
            catch (IOException) { throw new AmbiguousMoveException(); }
            if (Attributes(from) is not null || Attributes(to) is null) throw new AmbiguousMoveException();
            return;
        }
        throw new IOException($"无法搬移「{Path.GetFileName(from)}」。请检查访问权限或关闭占用项目的程序。",
            new Win32Exception(error));
    }

    [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileEx(string existing, string destination, uint flags);
}
