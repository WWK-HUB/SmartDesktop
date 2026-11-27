using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private long _relinkRevision;

    internal void BeginRelink(string? path)
    {
        ShowPanels();
        EndName();
        EndConfirm();
        RelinkBatchBox.IsChecked = path is null;
        RelinkSourceBox.Text = path ?? "";
        RelinkDestinationBox.Text = "";
        ClearRelinkPreview();
        RelinkEditor.Visibility = Visibility.Visible;
        RelinkEditor.BringIntoView();
        (path is null ? RelinkSourceBox : RelinkDestinationBox).Focus();
    }

    private void BatchRelink_Click(object sender, RoutedEventArgs e) => BeginRelink(null);

    private void ArchiveRelink_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is ArchiveRow row)
            BeginRelink(row.Item.ReplacementPath ?? row.StoredPath);
    }

    private void RelinkInputChanged(object sender, RoutedEventArgs e) => ClearRelinkPreview();

    private void ClearRelinkPreview()
    {
        if (RelinkMatches is null) return;
        RelinkMatches.ItemsSource = null;
        RelinkResult.Text = "";
        ApplyRelinkButton.IsEnabled = false;
    }

    private void CloseRelink_Click(object sender, RoutedEventArgs e) => CloseRelink();

    private void CloseRelink()
    {
        ClearRelinkPreview();
        RelinkEditor.Visibility = Visibility.Collapsed;
    }

    private void BrowseRelinkFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "选择分区应打开的文件", CheckFileExists = true };
        if (dialog.ShowDialog(this) == true)
        {
            RelinkBatchBox.IsChecked = false;
            RelinkDestinationBox.Text = dialog.FileName;
        }
    }

    private void BrowseRelinkFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择分区的新目录" };
        if (dialog.ShowDialog(this) == true) RelinkDestinationBox.Text = dialog.FolderName;
    }

    private void PreviewRelink_Click(object sender, RoutedEventArgs e)
    {
        var source = RelinkSourceBox.Text.Trim().Trim('"');
        var target = RelinkDestinationBox.Text.Trim().Trim('"');
        ClearRelinkPreview();
        _relinkRevision = _desktopPanels.Revision;
        DesktopRelinkRow[] rows;
        try
        {
            rows = RelinkBatchBox.IsChecked == true
                ? _desktopPanels.PreviewRelinkDirectory(source, target) : [_desktopPanels.PreviewRelink(source, target)];
        }
        catch (IOException error) { RelinkResult.Text = error.Message; return; }
        RelinkMatches.ItemsSource = rows;
        var matched = rows.Count(row => row.CanApply);
        ApplyRelinkButton.IsEnabled = matched != 0;
        RelinkResult.Text = rows.Length == 0 ? "原目录下没有失联项目。" : $"匹配 {matched} 项，待处理 {rows.Length - matched} 项。";
    }

    private void ApplyRelink_Click(object sender, RoutedEventArgs e)
    {
        if (RelinkMatches.ItemsSource is not DesktopRelinkRow[] rows) return;
        var selected = rows.Where(row => row.Selected && row.CanApply).ToArray();
        var error = _desktopPanels.ApplyRelink(selected, _relinkRevision);
        if (error is not null) { RelinkResult.Text = error; return; }
        CloseRelink();
        _organize?.InvalidateObservation();
        Status($"已重新关联 {selected.Length} 个项目。");
    }
}
