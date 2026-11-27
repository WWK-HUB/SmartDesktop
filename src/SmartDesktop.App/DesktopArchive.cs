using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using SmartDesktop.Application;

namespace SmartDesktop.App;

internal sealed partial class DesktopArchive(DesktopPanelStore store, string? desktop, string? root, string? sharedDesktop = null,
    Action<string, string>? moveWithPermission = null, string? defaultRecoveryParent = null)
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    internal const string RunningAppNotice = "这是 SmartDesktop 正在使用的程序或文件夹，需保留在原位以便下次启动。";
    private DesktopPanelState _state = new(1, []);

    internal IReadOnlyList<ArchivedDesktopItem> Items => _state.Archive ?? [];
    internal bool IncludeSharedDesktop => _state.IncludeSharedDesktop;
    internal bool KeepBoardOpen => _state.KeepBoardOpen;
    internal bool KeepBoardOnTop => _state.KeepBoardOnTop;
    internal PartitionAppearance Appearance => _state.Appearance?.Normalize() ?? PartitionAppearance.Default;
    internal DesktopWidget[] Widgets => _state.Widgets ?? [];
    internal Guid[] BoardOrder => DesktopBoardOrder.Normalize(_state.BoardOrder, _state.Panels, Widgets);
    internal string? DataRoot => store.DataRoot;
    internal DesktopPanel[] Panels => _state.Panels;
    internal DesktopHistoryEntry[] History => _state.History ?? [];
    internal bool HasPending => _state.Pending is not null;
    internal bool HasSharedRecovery => _state.Pending?.Items.Any(item => IsOnSharedDesktop(item.OriginalPath)) == true;

    internal bool IsOnDesktop(string path) => IsDirectChild(path, desktop);
    internal bool IsOnSharedDesktop(string path) => IsDirectChild(path, sharedDesktop);
    internal bool SupportsSharedDesktop => sharedDesktop is not null && CanUseLibraryFor(sharedDesktop);

    private string? LegacySharedRoot => store.DataRoot is { } data && sharedDesktop is not null &&
        !Paths.Equals(data, sharedDesktop) && !data.StartsWith(sharedDesktop + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
        Paths.Equals(Path.GetPathRoot(data), Path.GetPathRoot(sharedDesktop)) ? Path.Combine(data, "shared-desktop-archive") : null;

    internal static bool IsShortcutFile(string path) => IsShortcutName(path) && File.Exists(path);

    internal static bool IsShortcutName(string path) =>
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
        LoadState();
        RecoverPending(allowElevation);
        _ = RepairShortcuts();
        return _state.Panels;
    }

    private void RecoverPending(bool allowElevation)
    {
        if (_state.Pending is { } pending)
        {
            Undo(pending, pending.Items.Length, allowElevation);
            SaveState(_state with { Pending = null });
        }
    }

    internal ArchivedDesktopItem[] Prepare(IEnumerable<AiPanelItem> items) =>
        Prepare(items.Where(item => item.Archive).Select(item => item.Path));

    internal ArchivedDesktopItem[] Prepare(IEnumerable<string> paths) => [.. paths.Select(path =>
    {
        if (IsRunningAppPath(path)) throw new IOException(RunningAppNotice);
        if (!CanArchiveShortcut(path) || WorkingLibrary is not { } library)
            throw new IOException("只能收纳已核验的桌面快捷方式。请检查项目和收纳位置后重新预览。");
        return new ArchivedDesktopItem(path, Path.Combine(library.Working, Guid.NewGuid().ToString("N"), Path.GetFileName(path)),
            DesktopVerifiedCopy.HashFile(path));
    })];

    internal void SetIncludeSharedDesktop(bool enabled)
    {
        EnsureReady();
        if (enabled && !SupportsSharedDesktop) throw new IOException("请先选用与公用桌面同一磁盘的恢复位置。");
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
        [.. Items.Where(item => item.ReplacementPath is null || Path.Exists(item.StoredPath))
            .Select(item => new AiCandidateArchive(item.OriginalPath, item.StoredPath))];

    internal void Relink(DesktopPanel[] panels, IReadOnlyDictionary<string, string> replacements)
    {
        EnsureReady();
        var archive = Items.Select(item => replacements.TryGetValue(item.ReplacementPath ?? item.StoredPath, out var path)
            ? item with { ReplacementPath = path } : item).ToArray();
        SaveState(_state with { Panels = panels, Archive = archive, BoardOrder = DesktopBoardOrder.WithPanels(_state, panels) });
    }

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

    internal void Apply(DesktopPanel[] panels, ArchivedDesktopItem[] archived, string? historyTitle = null)
    {
        EnsureReady();
        var history = historyTitle is null ? _state.History : DesktopHistory.Append(_state, panels, archived, historyTitle);
        if (archived.Length == 0)
        {
            SaveState(_state with { Panels = panels, History = history, BoardOrder = DesktopBoardOrder.WithPanels(_state, panels) });
            return;
        }
        if (archived.Any(item => item.BackupHash is null || !CanArchiveShortcut(item.OriginalPath)) ||
            archived.Select(item => item.OriginalPath).Distinct(Paths).Count() != archived.Length)
            throw new IOException("该操作包含不可收纳或重复的项目。真实文件和文件夹只能添加引用。");
        EnsureRecoveryLibrary();
        Transition(panels, [.. Items, .. archived], new(false, archived), history);
    }

    internal void Restore(DesktopPanel[] panels, ArchivedDesktopItem[] returning)
    {
        if (returning.Length == 0 || returning.Any(item => !Items.Contains(item)))
            throw new IOException("收纳记录已变化，请重新选择。");
        var selected = returning.ToHashSet();
        Transition(panels, [.. Items.Where(item => !selected.Contains(item))], new(true, returning), _state.History);
    }

    internal void UndoGrouping(Guid id)
    {
        EnsureReady();
        var operation = History.FirstOrDefault(entry => entry.Id == id && !entry.Undone)
            ?? throw new IOException("这次整理已撤销或不在记录中。");
        var (panels, order) = DesktopHistory.UndoLayout(_state, operation);
        var history = History.Select(entry => entry.Id == id ? entry with { Undone = true } : entry).ToArray();
        if (operation.Archived.Length == 0)
        {
            SaveState(_state with { Panels = panels, History = history, BoardOrder = order });
            return;
        }
        var returning = operation.Archived.ToHashSet();
        var paths = returning.Select(item => item.StoredPath).ToHashSet(Paths);
        if (returning.Any(item => !Items.Contains(item) ||
                item.BackupHash is { } hash && Path.Exists(item.StoredPath) && !DesktopVerifiedCopy.Matches(item.StoredPath, hash)) ||
            panels.Any(panel => panel.Paths.Any(paths.Contains)))
            throw new IOException("快捷方式或关联分区在整理后发生了变化。请先处理冲突。");
        Transition(panels, [.. Items.Where(item => !returning.Contains(item))],
            new(true, operation.Archived), history, order);
    }

    private void Transition(DesktopPanel[] panels, ArchivedDesktopItem[] archive, DesktopArchiveTransaction pending,
        DesktopHistoryEntry[]? history, Guid[]? order = null)
    {
        EnsureReady();
        if (pending.Items.Select(item => Direction(pending, item).To).Distinct(Paths).Count() != pending.Items.Length)
            throw new IOException("所选项目会恢复到同一个路径。请一次只选其中一个。");
        var hashes = new List<string?>(pending.Items.Length);
        foreach (var item in pending.Items)
        {
            ValidatePaths(item);
            var (from, to) = Direction(pending, item);
            if (pending.Returning) RestoreWorkingCopy(item);
            var shortcutOnly = item.BackupHash is not null || IsOnSharedDesktop(item.OriginalPath);
            RequireAvailable(from, to, shortcutOnly);
            hashes.Add(item.BackupHash is not null ? pending.Returning ? DesktopVerifiedCopy.HashFile(from) : item.BackupHash : null);
            if (!pending.Returning)
                DesktopVerifiedCopy.Publish(from, _library!.BackupPath(item), item.BackupHash);
        }
        pending = pending with { SourceHashes = [.. hashes] };
        var old = _state;
        SaveState(old with { Pending = pending });
        var moved = 0;
        try
        {
            foreach (var item in pending.Items)
            {
                var (from, to) = Direction(pending, item);
                var shared = IsOnSharedDesktop(item.OriginalPath);
                var expectedHash = pending.SourceHashes![moved];
                if (!pending.Returning)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    ValidatePaths(item);
                }
                RequireAvailable(from, to, item.BackupHash is not null || shared);
                if (expectedHash is not null && !DesktopVerifiedCopy.Matches(from, expectedHash))
                    throw new IOException("快捷方式在确认后已变化，请重新检查。");
                using var verifiedBackup = !pending.Returning && expectedHash is not null
                    ? DesktopVerifiedCopy.OpenVerifiedBackup(_library!.BackupPath(item), expectedHash)
                    : null;
                Move(from, to, shared, allowElevation: true);
                moved++;
                if (expectedHash is not null && !DesktopVerifiedCopy.Matches(to, expectedHash))
                    throw new IOException("Windows 移动后的内容与已验证的快捷方式不一致。");
            }
            SaveState(old with { Panels = panels, Archive = archive, History = history,
                BoardOrder = order ?? DesktopBoardOrder.WithPanels(old, panels) });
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
            var expected = operation.SourceHashes?[index];
            if (original is not null && destination is null)
            {
                if (expected is not null && !DesktopVerifiedCopy.Matches(from, expected))
                    throw new IOException("等待恢复的快捷方式内容已变化，保留当前位置以便人工确认。");
                continue;
            }
            if (destination is null && original is null && expected is not null && item.BackupHash == expected)
            {
                // Rebuild the missing working file from the independently saved backup before reversing the move.
                if (RestoreWorkingCopy(item) && operation.Returning) continue;
            }
            var shared = IsOnSharedDesktop(item.OriginalPath);
            RequireAvailable(to, from, shared || item.BackupHash is not null);
            if (expected is not null && !DesktopVerifiedCopy.Matches(to, expected))
                throw new IOException("等待恢复的快捷方式内容已变化，保留当前位置以便人工确认。");
            Move(to, from, shared, allowElevation);
        }
    }

    private void ValidatePaths(ArchivedDesktopItem item)
    {
        var folder = Path.GetDirectoryName(item.StoredPath);
        var settings = store.DataRoot;
        var shared = IsOnSharedDesktop(item.OriginalPath);
        var parent = item.BackupHash is not null ? _library?.Working : shared ? LegacySharedRoot : root;
        if (!Paths.Equals(DesktopPanelStore.LocalPath(item.StoredPath), item.StoredPath) ||
            !Paths.Equals(DesktopPanelStore.LocalPath(item.OriginalPath), item.OriginalPath) ||
            parent is null || !(shared ? IsShortcutName(item.OriginalPath) && !IsReparsePoint(sharedDesktop!) : IsOnDesktop(item.OriginalPath)) ||
            folder is null || !Paths.Equals(Path.GetDirectoryName(folder), parent) ||
            !Guid.TryParseExact(Path.GetFileName(folder), "N", out _) ||
            !Paths.Equals(Path.GetFileName(item.OriginalPath), Path.GetFileName(item.StoredPath)) ||
            (settings is not null && (Paths.Equals(settings, item.OriginalPath) ||
                settings.StartsWith(item.OriginalPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) ||
            (item.BackupHash is not null && (!IsShortcutName(item.OriginalPath) || !_library!.SameVolume(item.OriginalPath))) ||
            IsReparsePoint(parent) || IsReparsePoint(folder))
            throw new IOException("收纳路径已变化，暂时无法安全搬移。");
        DesktopVerifiedCopy.CheckDirectories(Path.GetDirectoryName(item.OriginalPath)!);
        DesktopVerifiedCopy.CheckDirectories(folder);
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
        if (source is null || (source.Value & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0 ||
            (shortcutOnly && source.Value.HasFlag(FileAttributes.Directory)))
            throw new IOException($"无法搬移「{Path.GetFileName(from)}」。项目已移动或属于链接、在线占位文件。");
        if (Attributes(to) is not null)
            throw new IOException($"目标位置已有「{Path.GetFileName(to)}」。请处理同名项目后重试。");
    }

    private void EnsureReady()
    {
        if (!_loaded || RecoveryUnavailable) throw new IOException("分区或恢复清单暂不可用。请重新连接恢复目录。");
        if (_migrating) throw new IOException("正在迁移旧版收纳，请等待迁移结束。");
        if (_state.Pending is not null)
            throw new IOException("上一次搬移需要恢复。请重启 SmartDesktop。");
    }

    private void SaveState(DesktopPanelState state)
    {
        if (_library is { } library) library.Save(state);
        else store.SaveState(state);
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
