using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private ArchivedDesktopItem? _legacyLocationItem;

    private void RefreshRecoverySettings()
    {
        RecoverySettings.Visibility = _desktopPanels.CanConfigureRecovery ? Visibility.Visible : Visibility.Collapsed;
        var bound = _desktopPanels.HasRecoveryLocation;
        var parent = _desktopPanels.RecoveryParent;
        if (bound || string.IsNullOrWhiteSpace(RecoveryFolderBox.Text))
            RecoveryFolderBox.Text = parent ?? string.Empty;
        RecoveryFolderBox.IsReadOnly = bound;
        ConfigureRecoveryButton.IsEnabled = ImportRecoveryButton.IsEnabled = !bound && !_desktopPanels.StoreInvalid;
        OpenRecoveryWorkingButton.IsEnabled = _desktopPanels.RecoveryWorking is { } working && Directory.Exists(working);
        OpenRecoveryBackupButton.IsEnabled = _desktopPanels.RecoveryBackup is { } backup && Directory.Exists(backup);
        RecoveryLocationText.Text = bound
            ? "分区清单和快捷方式备份保存在所选位置的「SmartDesktop 恢复备份」。可使用资源管理器查看和备份。"
            : "默认使用 Windows 的「文档」目录。也可输入另一个已存在的本机目录。启用后，分区清单与快捷方式会存入此处。";
    }

    private void ConfigureRecovery_Click(object sender, RoutedEventArgs e) => ConfigureRecovery(import: false);
    private void ImportRecovery_Click(object sender, RoutedEventArgs e) => ConfigureRecovery(import: true);

    private void ConfigureRecovery(bool import)
    {
        var path = RecoveryFolderBox.Text.Trim().Trim('"');
        var error = _desktopPanels.ConfigureRecovery(path, import);
        RefreshSettings();
        if (error is null) _organize?.InvalidateObservation();
        Status(error ?? (import ? "已导入恢复清单并同步桌面分区。" : "已启用恢复目录。"));
    }

    private void OpenRecoveryWorking_Click(object sender, RoutedEventArgs e) => OpenRecoveryDirectory(_desktopPanels.RecoveryWorking);
    private void OpenRecoveryBackup_Click(object sender, RoutedEventArgs e) => OpenRecoveryDirectory(_desktopPanels.RecoveryBackup);

    private void OpenRecoveryDirectory(string? path)
    {
        if (path is null || !Directory.Exists(path)) { Status("此目录暂不可访问。"); return; }
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception) { Status("无法打开恢复目录。"); }
    }

    private string? RestoreAvailable(bool cancelPanels)
    {
        var result = _desktopPanels.RestoreAllAvailable(cancelPanels);
        var text = result.Issues.Length == 0 && cancelPanels ? "已取消全部分区并恢复桌面。" : result.Describe("恢复");
        ShowArchiveReport(text, showDetails: result.Issues.Length != 0);
        return null;
    }

    private void ShowArchiveReport(string text, bool showDetails)
    {
        ArchiveActionReport.Text = text;
        ArchiveActionReport.Visibility = showDetails ? Visibility.Visible : Visibility.Collapsed;
        Status(text.Split('\n')[0]);
        if (showDetails) ArchiveActionReport.BringIntoView();
    }

    private void MigrateLegacy_Click(object sender, RoutedEventArgs e) => AskLegacyMigration(_desktopPanels.LegacyItems);

    private void MigrateOne_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is ArchiveRow row) AskLegacyMigration([row.Item]);
    }

    private void ChooseLegacyLocation_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ArchiveRow row) return;
        _legacyLocationItem = row.Item;
        LegacyLocationTitle.Text = $"为「{row.Name}」选择恢复位置";
        LegacyLocationBox.Text = "";
        LegacyLocationEditor.Visibility = Visibility.Visible;
        LegacyLocationEditor.BringIntoView();
        LegacyLocationBox.Focus();
    }

    private void CancelLegacyLocation_Click(object sender, RoutedEventArgs e) => CloseLegacyLocation();

    private void CloseLegacyLocation()
    {
        _legacyLocationItem = null;
        LegacyLocationEditor.Visibility = Visibility.Collapsed;
    }

    private void MigrateToLocation_Click(object sender, RoutedEventArgs e)
    {
        if (_legacyLocationItem is not { } item) return;
        var parent = LegacyLocationBox.Text.Trim().Trim('"');
        if (DesktopPanelStore.LocalPath(parent) is null || !Directory.Exists(parent))
        {
            Status("请选择已存在的本机目录。");
            return;
        }
        CloseLegacyLocation();
        AskLegacyMigration([item], parent);
    }

    private void AskLegacyMigration(ArchivedDesktopItem[] items, string? parent = null)
    {
        if (items.Length == 0) return;
        var description = parent is null
            ? "真实文件和文件夹会复制回原位置，旧快捷方式会复制到受保护的收纳和备份目录。"
            : $"项目会复制到「{parent}」，分区将从新位置打开。";
        Ask($"迁移 {items.Length} 个旧版收纳项目？\n{description}旧副本会保留，同名内容不同或找不到的项目会跳过。",
            () =>
            {
                Start(async () =>
                {
                    Status("正在复制并校验旧版收纳项目…");
                    var result = await _desktopPanels.MigrateLegacyAsync(items, parent);
                    _organize?.InvalidateObservation();
                    ShowArchiveReport(result, showDetails: true);
                });
                return null;
            });
    }
}
