using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private void VerifyRelink(string evidence, Action<bool, string> check)
    {
        var root = Path.GetFullPath(Path.Combine(evidence, $"relink-{Guid.NewGuid():N}"));
        var oldRoot = Path.Combine(root, "旧项目");
        var newRoot = Path.Combine(root, "新项目");
        var settings = Path.Combine(root, "settings");
        var current = Directory.CreateDirectory(Path.Combine(newRoot, "文档")).FullName;
        var target1 = Path.Combine(current, "需求.txt");
        var target2 = Path.Combine(newRoot, "入口.lnk");
        File.WriteAllText(target1, "synthetic original");
        File.WriteAllText(target2, "synthetic link");
        var old1 = Path.Combine(oldRoot, "文档", "需求.txt");
        var old2 = Path.Combine(oldRoot, "入口.lnk");
        var unmatched = Path.Combine(oldRoot, "找不到.txt");
        var outside = Path.Combine(root, "旧项目副本", "需求.txt");
        var recovery = new ArchivedDesktopItem(Path.Combine(root, "桌面", "入口.lnk"), old2);
        var store = new DesktopPanelStore(settings);
        var panel = new DesktopPanel(Guid.NewGuid(), "重连验证", [old1, old2, unmatched, outside]);
        store.SaveState(new(1, [panel], Archive: [recovery]));
        using (var owner = new DesktopPanels(this, settings, nativeDesktop: false))
        {
            owner.Start();
            var preview = owner.PreviewRelinkDirectory(oldRoot, newRoot);
            check(preview.Length == 3 && preview.Count(row => row.CanApply) == 2 &&
                preview.Single(row => row.Source == old1).Target == target1 &&
                !preview.Any(row => row.Source == outside), "batch relink matches the relative path and ignores sibling directories");
            var missing = preview.Single(row => row.Source == unmatched);
            check(!missing.Selected && missing.Status.Contains("未匹配"), "unmatched paths appear in the preview without being selected");
            var beforeEdit = owner.Revision;
            owner.Rename(panel.Id, "新名字");
            check(owner.ApplyRelink(preview, beforeEdit) is not null && store.Load().Single().Paths.Contains(old1),
                "relink rejects a stale preview after the partition changes");
            check(owner.ApplyRelink(preview.Where(row => row.Selected), owner.Revision) is null &&
                owner.Panels.Single().Paths.SequenceEqual([target1, target2, unmatched, outside]) &&
                store.Read().Archive!.Single() == recovery with { ReplacementPath = target2 } &&
                File.ReadAllText(target1) == "synthetic original",
                "relink updates references and keeps the missing archive provenance");
        }
        using (var reopened = new DesktopPanels(this, settings, nativeDesktop: false))
        {
            reopened.Start();
            check(reopened.Panels.Single().Paths[0] == target1 && reopened.ArchiveItems.Single().StoredPath == old2,
                "relinked references and the original recovery path survive restart");
        }

        check(_desktopPanels.Create("测试重连") is null, "create a temporary card for the inline relink flow");
        var fixture = _desktopPanels.Panels.Single(item => item.Name == "测试重连");
        check(_desktopPanels.AddPaths(fixture.Id, [outside], []) is null, "add a synthetic missing reference");
        BeginRelink(outside);
        RelinkDestinationBox.Text = target1;
        PreviewRelink_Click(this, new RoutedEventArgs(Button.ClickEvent));
        check(RelinkEditor.Visibility == Visibility.Visible && ApplyRelinkButton.IsEnabled &&
            RelinkMatches.Items.Count == 1, "relink opens inline and displays the destination preview");
        ApplyRelinkButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(RelinkEditor.Visibility == Visibility.Collapsed && _desktopPanels.Panels.Single(item => item.Id == fixture.Id)
            .Paths.SequenceEqual([target1]), "confirming relink updates the actual card");
        _desktopPanels.Delete(fixture.Id);
    }
}
