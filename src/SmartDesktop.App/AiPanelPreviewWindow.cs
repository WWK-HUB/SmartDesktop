using System.Windows;
using System.Windows.Controls;
using SmartDesktop.Application;

namespace SmartDesktop.App;

/// <summary>确认前的最后一道闸：每一类动作分开计数，避免把「只改引用」看成「搬文件」。</summary>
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
            Text = "确认后，所有分区会在桌面右侧排列。可上下滚动浏览，单击图标打开项目。",
            Style = (Style)owner.FindResource("Body"), Margin = new Thickness(0, 8, 0, 6)
        });
        var counts = plan.Groups.SelectMany(group => group.Items)
            .GroupBy(item => item.Action).ToDictionary(group => group.Key, group => group.Count());
        int Count(AiCandidateAction action) => counts.GetValueOrDefault(action);
        var archive = Count(AiCandidateAction.Archive);
        var regroup = Count(AiCandidateAction.Regroup);
        var reference = Count(AiCandidateAction.Reference);
        header.Children.Add(new TextBlock
        {
            Text = $"桌面搬入收纳 {archive} 项 · 已收纳项目重新分组 {regroup} 项 · 仅移动分区引用 {reference} 项 · 保持原状 {plan.Omitted} 项。",
            FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
        });
        if (archive > 0)
            header.Children.Add(new TextBlock
            {
                Text = "搬到本机收纳目录的项目可从「恢复收纳」移回桌面。同步桌面的变更可能同步到其他设备。",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
            });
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
                items.Children.Add(new TextBlock
                {
                    Text = $"{item.Name} · {item.Verb}", ToolTip = item.Path,
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0)
                });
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
