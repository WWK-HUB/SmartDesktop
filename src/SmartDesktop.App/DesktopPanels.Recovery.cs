using System.ComponentModel;
using System.IO;
using System.Text.Json;

namespace SmartDesktop.App;

internal sealed partial class DesktopPanels
{
    internal bool CanConfigureRecovery => _archive.CanConfigureRecovery;
    internal bool HasRecoveryLocation => _archive.HasRecoveryLocation;
    internal string? RecoveryParent => _archive.RecoveryParent;
    internal string? RecoveryWorking => _archive.RecoveryWorking;
    internal string? RecoveryBackup => _archive.RecoveryBackup;

    internal ArchivedDesktopItem[] LegacyItems => [.. ArchiveItems.Where(item => item.BackupHash is null)];

    internal string? ConfigureRecovery(string path, bool import)
    {
        if (_invalidStore) return "当前分区数据暂不可读，请先尝试重新连接恢复目录。";
        try { _archive.ConfigureRecovery(path, import); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or Win32Exception)
        {
            PublishArchiveChanges();
            return error.Message;
        }
        PublishArchiveChanges();
        return null;
    }

    internal int RepairArchiveShortcuts()
    {
        var repaired = _archive.RepairShortcuts();
        _board?.CheckVisibleIcons(force: true);
        return repaired;
    }

    internal async Task<string> MigrateLegacyAsync(ArchivedDesktopItem[] items, string? alternativeFolder = null)
    {
        if (_invalidStore) return "请先重新连接恢复目录。";
        try
        {
            var result = await _archive.MigrateLegacyAsync(items, alternativeFolder);
            PublishArchiveChanges();
            return result.Describe("迁移");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or Win32Exception)
        {
            PublishArchiveChanges();
            return error.Message;
        }
    }

    private void PublishArchiveChanges()
    {
        _panels = _archive.Panels;
        Revision++;
        RefreshBoard();
        Changed?.Invoke();
    }
}
