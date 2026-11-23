using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace SmartDesktop.App;

internal sealed class DesktopArchiveWindow : Window
{
    private sealed record Row(ArchivedDesktopItem Item)
    {
        public string Name => Path.GetFileName(Item.OriginalPath);
        public string OriginalPath => Item.OriginalPath;
    }

    internal DesktopArchiveWindow(Window owner, IReadOnlyList<ArchivedDesktopItem> items,
        Func<Window, ArchivedDesktopItem[], bool> restore)
    {
        Owner = owner;
        Title = "恢复收纳";
        Width = 620;
        Height = 420;
        MinWidth = 450;
        MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = owner.FontFamily;
        FontSize = 14;
        Background = (System.Windows.Media.Brush)owner.FindResource("CanvasBrush");
        var rows = new ObservableCollection<Row>(items.Select(item => new Row(item)));
        var body = new DockPanel { Margin = new Thickness(22) };
        var hint = new TextBlock
        {
            Text = rows.Count == 0 ? "这里会显示智能整理搬走的桌面项目。" : "选择要恢复的项目。恢复会将它们移回原桌面路径。",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        };
        DockPanel.SetDock(hint, Dock.Top);
        body.Children.Add(hint);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var back = new Button { Content = "关闭", IsCancel = true, Margin = new Thickness(0, 10, 10, 0) };
        var apply = new Button
        {
            Content = "恢复到桌面", Style = (Style)owner.FindResource("Primary"), Margin = new Thickness(0, 10, 0, 0),
            IsEnabled = false
        };
        actions.Children.Add(back);
        actions.Children.Add(apply);
        DockPanel.SetDock(actions, Dock.Bottom);
        body.Children.Add(actions);
        var list = new DataGrid
        {
            ItemsSource = rows, IsReadOnly = true, AutoGenerateColumns = false,
            CanUserAddRows = false, SelectionMode = DataGridSelectionMode.Extended
        };
        list.Columns.Add(new DataGridTextColumn { Header = "项目", Binding = new Binding(nameof(Row.Name)), Width = 158 });
        list.Columns.Add(new DataGridTextColumn { Header = "原桌面路径", Binding = new Binding(nameof(Row.OriginalPath)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        list.SelectionChanged += (_, _) => apply.IsEnabled = list.SelectedItems.Count != 0;
        apply.Click += (_, _) =>
        {
            var selected = list.SelectedItems.Cast<Row>().ToArray();
            if (selected.Length == 0 || MessageBox.Show(this, $"将 {selected.Length} 个项目移回原桌面路径？",
                    "确认恢复", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK)
                return;
            if (!restore(this, selected.Select(row => row.Item).ToArray())) return;
            foreach (var row in selected) rows.Remove(row);
            hint.Text = $"已恢复 {selected.Length} 项。剩余 {rows.Count} 项收纳记录。";
        };
        body.Children.Add(list);
        Content = body;
    }
}
