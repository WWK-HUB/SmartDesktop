using System.ComponentModel;
using System.IO;
using System.Text.Json;

namespace SmartDesktop.App;

internal sealed record ArchiveBatchResult(int Completed, string[] Issues)
{
    internal string Describe(string action) => Issues.Length == 0 ? $"已{action} {Completed} 项。" :
        $"已{action} {Completed} 项，{Issues.Length} 项待处理，相关记录已保留。\n" +
        string.Join("\n", Issues.Take(4)) + (Issues.Length > 4 ? "\n其余待处理项可在「已收纳项目」查看。" : "");
}

internal sealed partial class DesktopArchive
{
    private DesktopRecoveryLibrary? _library;
    private DesktopRecoveryLocation? _location;
    private bool _loaded;
    private bool _migrating;

    internal bool IsMigrating => _migrating;
    internal bool HasRecoveryLocation => _location is not null;
    internal string? RecoveryParent => _location?.Parent ?? defaultRecoveryParent;
    internal string? RecoveryBackup => _library?.Backup;
    internal string? RecoveryWorking => _library?.Working;
    internal bool CanConfigureRecovery => store.DataRoot is not null;
    internal bool RecoveryUnavailable => _location is not null &&
        (_library is null || !File.Exists(_library.ManifestPath));

    private DesktopRecoveryLibrary? WorkingLibrary =>
        _library ?? (defaultRecoveryParent is null ? null : new DesktopRecoveryLibrary(defaultRecoveryParent));

    internal bool CanArchiveShortcut(string path)
    {
        if (!_loaded || HasPending || _migrating || RecoveryUnavailable || !IsShortcutName(path) || IsRunningAppPath(path) ||
            !(IsOnDesktop(path) || IncludeSharedDesktop && IsOnSharedDesktop(path)) || !CanUseLibraryFor(path) ||
            Items.Any(item => Paths.Equals(path, item.OriginalPath))) return false;
        try { return DesktopVerifiedCopy.IsPlainFile(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    private bool CanUseLibraryFor(string path)
    {
        if (store.DataRoot is null || WorkingLibrary is not { } library || !library.SameVolume(path)) return false;
        try
        {
            library.ValidateLocation(store.DataRoot, desktop, sharedDesktop);
            DesktopVerifiedCopy.CheckDirectories(Path.GetDirectoryName(path)!);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    private void LoadState()
    {
        _loaded = false;
        var local = store.ReadIfPresent();
        if (local?.Recovery is { } location)
        {
            _location = location;
            var library = OpenLibrary(location.Parent);
            var recovered = library.Read();
            if (recovered?.LibraryId != location.Id)
                throw new IOException("找不到匹配的恢复清单。请还原原恢复目录，再点击「重新连接」。");
            _state = recovered;
            _library = library;
        }
        else
        {
            _state = local ?? new(1, []);
            _library = null;
            _location = null;
            if (local is null && defaultRecoveryParent is not null)
            {
                var library = new DesktopRecoveryLibrary(defaultRecoveryParent);
                if (File.Exists(library.ManifestPath))
                {
                    library.ValidateLocation(store.DataRoot, desktop, sharedDesktop);
                    var snapshot = library.Read() ?? throw new IOException("恢复清单已不可用。");
                    ConnectLibrary(library, snapshot);
                }
            }
        }
        _loaded = true;
    }

    private DesktopRecoveryLibrary OpenLibrary(string path)
    {
        var parent = DesktopPanelStore.LocalPath(path) ?? throw new IOException("请选择已存在的本机文件夹。");
        var library = new DesktopRecoveryLibrary(parent);
        library.ValidateLocation(store.DataRoot, desktop, sharedDesktop);
        return library;
    }

    internal void ConfigureRecovery(string path, bool import)
    {
        if (store.DataRoot is null) throw new IOException("演示模式不写入恢复目录。");
        if (_location is not null) throw new IOException("此布局已绑定恢复目录。请保持原目录位置。");
        EnsureReady();
        var library = OpenLibrary(path);
        var snapshot = library.Read();
        if (import)
        {
            if (snapshot is null) throw new IOException("所选位置没有 SmartDesktop 恢复清单。");
            if (!CanImport(snapshot))
                throw new IOException("当前分区或小组件已有内容，导入会覆盖这些记录。请先保留现有配置，再从空配置导入。");
        }
        else
        {
            if (snapshot is not null) throw new IOException("这个位置已有恢复清单。请使用「导入恢复清单」。");
            snapshot = _state with { LibraryId = Guid.NewGuid() };
            library.Save(snapshot, create: true);
        }
        ConnectLibrary(library, snapshot);
        RecoverPending(allowElevation: false);
        _ = RepairShortcuts();
    }

    private bool CanImport(DesktopPanelState snapshot)
    {
        if (_state is { Panels.Length: 0, Pending: null } && Items.Count == 0 && Widgets.Length == 0 &&
            _state.Appearance is null && !_state.IncludeSharedDesktop && _state.KeepBoardOpen && !_state.KeepBoardOnTop)
            return true;
        // Enables retry after the external snapshot was written but registering its location did not complete.
        return JsonSerializer.Serialize(_state with { LibraryId = snapshot.LibraryId }) == JsonSerializer.Serialize(snapshot);
    }

    private void ConnectLibrary(DesktopRecoveryLibrary library, DesktopPanelState snapshot)
    {
        var location = new DesktopRecoveryLocation(snapshot.LibraryId!.Value, library.Parent);
        store.SaveState(new(2, [], Recovery: location));
        _library = library;
        _location = location;
        _state = snapshot;
    }

    private void EnsureRecoveryLibrary()
    {
        if (_library is not null) return;
        if (defaultRecoveryParent is null) throw new IOException("请在设置中选择恢复位置后重试。");
        ConfigureRecovery(defaultRecoveryParent, import: false);
    }

    internal int RepairShortcuts()
    {
        if (!_loaded || HasPending || _migrating || _library is null) return 0;
        var repaired = 0;
        foreach (var item in Items)
        {
            if (item.BackupHash is null) continue;
            try
            {
                if (RestoreWorkingCopy(item)) repaired++;
                var backup = _library.BackupPath(item);
                if (Attributes(backup) is null && DesktopVerifiedCopy.Matches(item.StoredPath, item.BackupHash))
                {
                    ValidatePaths(item);
                    DesktopVerifiedCopy.Publish(item.StoredPath, backup, item.BackupHash);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { Console.Error.WriteLine($"Desktop shortcut repair deferred ({error.HResult:X8})."); }
        }
        return repaired;
    }

    internal void TryRepairShortcut(ArchivedDesktopItem item)
    {
        if (!_loaded || HasPending || _migrating || _library is null) return;
        try { _ = RestoreWorkingCopy(item); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { Console.Error.WriteLine($"Desktop shortcut repair deferred ({error.HResult:X8})."); }
    }

    private bool RestoreWorkingCopy(ArchivedDesktopItem item)
    {
        if (item.BackupHash is null || Attributes(item.StoredPath) is not null) return false;
        ValidatePaths(item);
        var source = _library!.BackupPath(item);
        if (Attributes(source) is null) return false;
        DesktopVerifiedCopy.Publish(source, item.StoredPath, item.BackupHash);
        return true;
    }

    internal async Task<ArchiveBatchResult> MigrateLegacyAsync(ArchivedDesktopItem[] requested, string? alternativeFolder = null)
    {
        EnsureReady();
        if (requested.Length == 0) return new(0, []);
        EnsureRecoveryLibrary();
        _migrating = true;
        try
        {
            var completed = 0;
            var issues = new List<string>();
            foreach (var item in requested)
            {
                try
                {
                    if (item.BackupHash is not null || !Items.Contains(item))
                        throw new IOException("旧版收纳记录已变化。");
                    ValidatePaths(item);
                    var original = item.OriginalPath;
                    var parent = Path.GetDirectoryName(original)!;
                    if (alternativeFolder is not null)
                    {
                        parent = DesktopPanelStore.LocalPath(alternativeFolder)
                            ?? throw new IOException("请输入可访问的本机目录。");
                        if (!Directory.Exists(parent)) throw new IOException("请选择已存在的文件夹。");
                        if (InsideArchive(parent) || DesktopRecoveryLibrary.IsApplicationData(parent))
                            throw new IOException("请选择收纳、备份及应用数据目录以外的位置。");
                        DesktopVerifiedCopy.CheckDirectories(parent);
                    }
                    var finalPath = Path.Combine(parent, Path.GetFileName(original));
                    var library = _library!;
                    var protectedItem = await Task.Run(() =>
                    {
                        if (alternativeFolder is null && IsShortcutName(original) && DesktopVerifiedCopy.IsPlainFile(item.StoredPath))
                        {
                            if (!library.SameVolume(original))
                                throw new IOException("此快捷方式与恢复目录不在同一磁盘。可单独恢复到桌面或选择其他位置。");
                            var copy = new ArchivedDesktopItem(original,
                                Path.Combine(library.Working, Path.GetFileName(Path.GetDirectoryName(item.StoredPath))!, Path.GetFileName(original)),
                                DesktopVerifiedCopy.HashFile(item.StoredPath));
                            DesktopVerifiedCopy.Publish(item.StoredPath, library.BackupPath(copy), copy.BackupHash);
                            DesktopVerifiedCopy.Publish(item.StoredPath, copy.StoredPath, copy.BackupHash);
                            return copy;
                        }
                        DesktopVerifiedCopy.Publish(item.StoredPath, finalPath);
                        return null;
                    });
                    var path = protectedItem?.StoredPath ?? finalPath;
                    SaveState(_state with
                    {
                        Panels = [.. _state.Panels.Select(panel => panel with
                        {
                            Paths = [.. panel.Paths.Select(existing => Paths.Equals(existing, item.StoredPath) ? path : existing).Distinct(Paths)]
                        })],
                        Archive = [.. Items.Select(entry => entry == item ? protectedItem : entry).OfType<ArchivedDesktopItem>()]
                    });
                    completed++;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
                {
                    var name = Path.GetFileName(item.OriginalPath);
                    issues.Add($"{name} · {error.Message}");
                }
            }
            return new(completed, [.. issues]);
        }
        finally { _migrating = false; }
    }

    private bool InsideArchive(string parent) =>
        new[] { store.DataRoot, root, LegacySharedRoot, _library?.Working, _library?.Backup }.OfType<string>()
            .Any(path => Paths.Equals(path, parent) ||
                parent.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
}
