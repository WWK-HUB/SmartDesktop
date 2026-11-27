using System.IO;
using SmartDesktop.Application;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private void VerifyBoardHistory(string evidence, Action<bool, string> check)
    {
        var root = Path.GetFullPath(Path.Combine(evidence, $"history-{Guid.NewGuid():N}"));
        var desktop = Directory.CreateDirectory(Path.Combine(root, "Desktop")).FullName;
        var documents = Directory.CreateDirectory(Path.Combine(root, "Documents")).FullName;
        var store = new DesktopPanelStore(Path.Combine(root, "Settings"));
        var library = new DesktopRecoveryLibrary(documents);
        DesktopArchive Archive() => new(store, desktop, null, defaultRecoveryParent: documents);
        var one = Write(desktop, "说明.txt", "unchanged regular content");
        var two = Write(root, "另一个.txt", "other change");
        var shortcut = Write(desktop, "应用.url", "[InternetShortcut]\r\nURL=https://example.invalid/");
        var partition = new DesktopPanel(Guid.NewGuid(), "原资料", [one, shortcut]);
        var source = new DesktopPanel(Guid.NewGuid(), "后来来源", [two]);
        var target = new DesktopPanel(Guid.NewGuid(), "后来目标", []);
        store.Save([partition, source, target]);
        Guid arrange;
        Guid drag;
        using (var owner = new DesktopPanels(this, false, Archive()))
        {
            owner.Start();
            var plan = new AiDesktopPanelPlan([new("智能分区", [new("one", "说明", one), new("link", "应用", shortcut, AiCandidateAction.Archive)])], 0);
            check(owner.Apply(plan) is null && owner.History.Length == 1 && !File.Exists(shortcut) &&
                library.Store.Read().History!.Single().Archived.Length == 1, "AI grouping records layout and physical intake in the same manifest");
            arrange = owner.History[0].Id;
            var card = owner.Board!.Cards.Single(value => value.PanelId == target.Id);
            check(owner.MoveReference(source.Id, card, two, null) && owner.History[0].Title == "跨分区拖动",
                "moving an item between two partitions records a separate action");
            drag = owner.History[0].Id;
        }
        using var restored = new DesktopPanels(this, false, Archive());
        restored.Start();
        check(restored.History.Select(entry => entry.Id).SequenceEqual([drag, arrange]),
            "grouping history is ordered and retained across restart");
        File.WriteAllText(shortcut, "different shortcut at the original location");
        var stored = restored.ArchiveItems.Single();
        check(restored.UndoGrouping(arrange) is not null && File.Exists(stored.StoredPath) &&
            File.ReadAllText(shortcut) == "different shortcut at the original location" && !restored.History.Last().Undone,
            "undo checks for a conflicting desktop file before changing grouping or history");
        File.Delete(shortcut);
        check(restored.UndoGrouping(arrange) is null && restored.History.Last().Undone && restored.ArchiveItems.Length == 0 &&
            restored.Panels.Single(p => p.Id == partition.Id).Paths.SequenceEqual([one, shortcut]) &&
            restored.Panels.Single(p => p.Id == target.Id).Paths.SequenceEqual([two]) && File.Exists(shortcut) &&
            File.Exists(library.BackupPath(stored)), "undo of an earlier action preserves the independent later drag and shortcut backup");
        var unrelated = Write(root, "冲突.txt", "later same-group change");
        check(restored.AddReference(target.Id, unrelated) is null && restored.UndoGrouping(drag) is not null &&
            restored.Panels.Single(p => p.Id == target.Id).Paths.SequenceEqual([two, unrelated]),
            "undo stops when the affected partition has a conflicting later edit");
    }
}
