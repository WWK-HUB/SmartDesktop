using System.Windows;
using System.Windows.Controls;

namespace SmartDesktop.App;

internal sealed class AiPanelPreviewWindow : Window
{
    internal Button ConfirmButton { get; }

    internal AiPanelPreviewWindow(Window owner, AiDesktopPanelPlan plan)
    {
        Owner = owner;
        Title = "确认智能分区方案";
        Width = 545;
        Height = 510;
        MinWidth = 450;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontSize = 14;
        FontFamily = owner.FontFamily;
        Background = (System.Windows.Media.Brush)owner.FindResource("CanvasBrush");
        Foreground = (System.Windows.Media.Brush)owner.FindResource("Ink");
        var layout = new DockPanel { Margin = new Thickness(22) };
        var header = new StackPanel();
        header.Children.Add(new TextBlock
        {
            Text = $"{plan.Groups.Length} 个分区 · {plan.Count} 个图标",
            FontSize = 24, FontWeight = FontWeights.SemiBold
        });
        header.Children.Add(new TextBlock
        {
            Text = "确认后可在桌面分区直接打开项目。空间不足时，分区会集中在同一个组件中切换。",
            Style = (Style)owner.FindResource("Body"), Margin = new Thickness(0, 8, 0, 6)
        });
        var moving = plan.Groups.Sum(group => group.Items.Count(item => item.Archive));
        header.Children.Add(new TextBlock
        {
            Text = $"搬移 {moving} 项到本机收纳目录 · 添加 {plan.Count - moving} 项引用。" +
                (moving > 0 ? " 可从「恢复收纳」移回桌面。同步桌面的变更可能同步到其他设备。" : ""),
            FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
        });
        if (plan.Omitted > 0) header.Children.Add(new TextBlock { Text = $"本次跳过 {plan.Omitted} 项未采纳、无法识别路径或重复的图标。", TextWrapping = TextWrapping.Wrap });
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var back = new Button { Content = "返回编辑", IsCancel = true, Margin = new Thickness(0, 10, 10, 0) };
        ConfirmButton = new Button { Content = "确认应用分区", Style = (Style)owner.FindResource("Primary"), Margin = new Thickness(0, 10, 0, 0) };
        ConfirmButton.Click += (_, _) => DialogResult = true;
        actions.Children.Add(back);
        actions.Children.Add(ConfirmButton);
        DockPanel.SetDock(actions, Dock.Bottom);
        layout.Children.Add(actions);
        var groups = new StackPanel();
        foreach (var group in plan.Groups)
        {
            var items = new StackPanel { Margin = new Thickness(14, 2, 0, 6) };
            foreach (var item in group.Items)
                items.Children.Add(new TextBlock { Text = item.Name + (item.Archive ? " · 搬移" : " · 引用"), ToolTip = item.Path, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            groups.Children.Add(new Expander
            {
                Header = $"{group.Name} · {group.Count} 项", Content = items,
                Margin = new Thickness(0, 6, 0, 0), IsExpanded = plan.Groups.Length <= 4
            });
        }
        layout.Children.Add(new ScrollViewer { Content = groups, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 0) });
        Content = layout;
    }
}
