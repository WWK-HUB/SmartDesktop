using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private void VerifyPanelPresentation(string evidence, Action<bool, string> check)
    {
        var root = Directory.CreateDirectory(Path.Combine(evidence, $"views-{Guid.NewGuid():N}")).FullName;
        var folder = Directory.CreateDirectory(Path.Combine(root, "Folder")).FullName;
        var doc = Write(root, "Alpha.txt", "text");
        var link = Write(root, "Zebra.url", "[InternetShortcut]");
        var store = new DesktopPanelStore(root);
        var first = new DesktopPanel(Guid.NewGuid(), "项目", [link, doc, folder]);
        var second = new DesktopPanel(Guid.NewGuid(), "收集", []);
        string?[] order(DesktopPanelCard card) => card.ItemsList.Items.Cast<object>()
            .Select(item => item.GetType().GetProperty("Path")?.GetValue(item) as string).ToArray();
        store.Save([first, second]);
        using (var owner = new DesktopPanels(this, root, false))
        {
            owner.Start();
            var card = owner.Board!.Cards.Single(item => item.PanelId == first.Id);
            check(order(card).SequenceEqual(first.Paths), "old partitions default to grid and preserve manual order");
            card.ListViewMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            card.NameSortMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            check(card.ItemsList.ItemsPanel == card.Resources["CompactRows"] && order(card).SequenceEqual([doc, folder, link]),
                "WPF partition menu switches to a compact list sorted by name");
            card.ItemsList.SelectedIndex = 2;
            card.PinItemMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            check(order(card).SequenceEqual([link, doc, folder]) && card.ItemsList.SelectedIndex == 0,
                "pin brings the selected item to the top and preserves selection");
            card.TypeSortMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            check(order(card).SequenceEqual([link, folder, doc]), "type sorting groups folders before ordinary files and respects pins");
            card.RecentSortMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            check(owner.RecordOpened(first.Id, folder, DateTimeOffset.UtcNow) is null &&
                order(card).SequenceEqual([link, folder, doc]) && !owner.MoveReference(first.Id, card, folder, link),
                "recent opens sort the displayed list and sorted cards keep their manual order");
            var secondCard = owner.Board.Cards.Single(item => item.PanelId == second.Id);
            check(owner.MoveReference(first.Id, secondCard, link, null) && owner.Panels[1].Pinned!.Single() == link &&
                owner.UndoGrouping(owner.History[0].Id) is null, "cross-partition moves transfer pins and remain undoable");
        }
        using var reopened = new DesktopPanels(this, root, false);
        reopened.Start();
        check(reopened.Panels[0] is { View: PanelView.List, Sort: PanelSort.Recent } restored &&
            restored.Pinned!.Single() == link && restored.Recent!.Single().Path == folder &&
            restored.Paths.SequenceEqual(first.Paths), "list mode, sort, pin and underlying arrangement survive restart");
    }
}
