using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.App;

public partial class MainWindow
{
    /// <summary>Offscreen WPF routed-control checks on synthetic data; not user/G1/G2/G3 acceptance.</summary>
    private async Task RunUiSelfTest()
    {
        const string folder = "artifacts/phase-01-a-ui";
        Directory.CreateDirectory(folder);
        var bindingErrors = new BindingErrors();
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var checks = new List<string>();
        var progress = Path.Combine(folder, "progress.log");
        File.WriteAllText(progress, string.Empty);
        void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
            checks.Add(name);
            // 逐条落盘，卡住时能看出停在哪一句。
            File.AppendAllText(progress, $"{checks.Count:D3} {name}{Environment.NewLine}");
        }
        async Task Click(Button button)
        {
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Check(button.IsEnabled, $"enabled:{button.Name}");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await _pendingOperation;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        }
        try
        {
            var moveRoot = Path.GetFullPath(Path.Combine(folder, $"archive-{Guid.NewGuid():N}"));
            var desktop = Directory.CreateDirectory(Path.Combine(moveRoot, "Desktop fixture")).FullName;
            var data = Path.Combine(moveRoot, "Settings");
            var archivePath = DesktopArchive.StorageDirectory(data, desktop)!;
            var archiveStore = new DesktopPanelStore(data);
            var archive = new DesktopArchive(archiveStore, desktop, archivePath);
            var document = Path.Combine(desktop, "用例.txt");
            var shortcut = Path.Combine(desktop, "启动快捷方式.lnk");
            var directory = Directory.CreateDirectory(Path.Combine(desktop, "用例文件夹")).FullName;
            File.WriteAllText(document, "document payload");
            File.WriteAllText(shortcut, "synthetic shortcut bytes");
            File.WriteAllText(Path.Combine(directory, "child.txt"), "nested payload");
            var original = new[] { document, shortcut, directory };
            var manual = new DesktopPanel(Guid.NewGuid(), "手动收藏", [document]);
            archiveStore.Save([manual]);
            var archivedPlan = new AiDesktopPanelPlan([new("已收纳资料",
                original.Select((path, index) => new AiPanelItem($"p{index}", Path.GetFileName(path), path, AiCandidateAction.Archive)).ToArray())], 0);
            using (var archivedPanels = new DesktopPanels(this, false, archive))
            {
                archivedPanels.Start();
                Check(archivedPanels.Apply(archivedPlan) is null, "approved archive plan applies to the synthetic desktop");
                var state = archiveStore.Read();
                var entries = state.Archive!;
                var destinations = entries.Select(entry => entry.StoredPath).ToArray();
                Check(!File.Exists(document) && !File.Exists(shortcut) && !Directory.Exists(directory) &&
                    File.ReadAllText(destinations[0]) == "document payload" &&
                    File.ReadAllText(destinations[1]) == "synthetic shortcut bytes" &&
                    File.ReadAllText(Path.Combine(destinations[2], "child.txt")) == "nested payload",
                    "original file, shortcut and directory are moved without changing their contents");
                // 被智能整理接管的项目会从旧分区移走引用（「仅移动分区引用」），
                // 保留旧引用会让同一项目在两张卡片里重复出现。
                Check(state.Panels.Single(panel => panel.AiManaged).Paths.SequenceEqual(destinations) &&
                    state.Panels.Single(panel => panel.Id == manual.Id).Paths.Length == 0 &&
                    state.Pending is null,
                    "existing and new components open the new paths after an atomic commit");
                var cachedFolder = await DesktopFileIcons.GetAsync(destinations[2]);
                Check(cachedFolder is { Availability.Kind: DesktopItemKind.Folder, Image.IsFrozen: true },
                    "the archive initially displays a Windows folder icon");
                var offline = archivePath + "-offline";
                Directory.Move(archivePath, offline);
                var missingFolder = await DesktopFileIcons.GetAsync(destinations[2]);
                var missingLink = await DesktopFileIcons.GetAsync(destinations[1]);
                Check(missingFolder is { Availability.Access: DesktopItemAccess.Missing, Image: null } &&
                    missingLink is { Availability: { Access: DesktopItemAccess.Missing, Kind: DesktopItemKind.Shortcut }, Image: null },
                    "a missing archive produces explicit missing states instead of cached or generic paper icons");
                var newShortcut = Path.Combine(desktop, "新增.lnk");
                File.WriteAllText(newShortcut, "new fixture shortcut");
                var before = File.ReadAllBytes(Path.Combine(data, "desktop-panels.json"));
                var intakeError = archivedPanels.AddPaths(manual.Id, [newShortcut], archiveDesktopShortcuts: true, sharedConfirmed: false);
                Check(intakeError == DesktopArchive.MissingIntakeRoot && !Directory.Exists(archivePath) && File.Exists(newShortcut) &&
                    before.SequenceEqual(File.ReadAllBytes(Path.Combine(data, "desktop-panels.json"))),
                    "a missing archive prevents new intake without creating a replacement root or losing records");
                Directory.CreateDirectory(archivePath);
                Check(archivedPanels.AddPaths(manual.Id, [newShortcut], archiveDesktopShortcuts: true, sharedConfirmed: false)
                    == DesktopArchive.MissingIntakeRoot && before.SequenceEqual(File.ReadAllBytes(Path.Combine(data, "desktop-panels.json"))),
                    "an empty replacement directory does not hide a missing archive");
                Directory.Delete(archivePath);
                Directory.Move(offline, archivePath);
                var recoveredFolder = await DesktopFileIcons.GetAsync(destinations[2]);
                Check(recoveredFolder is { Availability: { Available: true, Kind: DesktopItemKind.Folder }, Image.IsFrozen: true },
                    "restoring the same folder path reloads its Windows icon without restarting the process");
                var longFolder = Directory.CreateDirectory(Path.Combine(moveRoot, new string('a', 170), new string('b', 170))).FullName;
                var longIcon = await DesktopFileIcons.GetAsync(longFolder);
                Check(longFolder.Length >= 260 && longIcon is { Availability.Kind: DesktopItemKind.Folder, Image.IsFrozen: true },
                    "an existing long-path folder keeps a Windows folder icon");
                File.WriteAllText(document, "new unrelated document");
                Check(archivedPanels.RestoreArchive(entries)?.Contains("已有") == true &&
                    File.ReadAllText(document) == "new unrelated document" && File.Exists(destinations[0]) &&
                    archivedPanels.Panels.Single(panel => panel.AiManaged).Paths.SequenceEqual(destinations),
                    "restore conflicts leave the unrelated file and existing board references intact");
                File.Delete(document);
                Check(archivedPanels.RestoreArchive(entries) is null &&
                    File.ReadAllText(document) == "document payload" && File.Exists(shortcut) && Directory.Exists(directory) &&
                    archiveStore.Read().Archive!.Length == 0 &&
                    archiveStore.Load().Single().Id == manual.Id && archiveStore.Load().Single().Paths.Length == 0 &&
                    archivedPanels.Board!.Cards.Single().PanelId == manual.Id,
                    "restoring all files removes their aliases and the emptied smart card, while keeping the manual card");

                Check(archivedPanels.Apply(archivedPlan) is null, "archive fixture for second pass is ready");
                var archivedShortcut = archiveStore.Read().Archive!.Single(item => item.OriginalPath == shortcut);
                var regain = new AiDesktopPanelPlan([new(manual.Name,
                    [new("regroup", "启动快捷方式", archivedShortcut.StoredPath, AiCandidateAction.Regroup)])], 2);
                Check(archivedPanels.Apply(regain) is null && archivedPanels.Panels.Length == 2 &&
                    archivedPanels.Panels[0].Id == manual.Id && archivedPanels.Panels[0].Paths.SequenceEqual([archivedShortcut.StoredPath]) &&
                    archiveStore.Read().Archive!.Length == 3 && File.Exists(archivedShortcut.StoredPath),
                    "regrouping reuses a matching manual card and keeps the stored shortcut at the same path");
                foreach (var panel in archivedPanels.Panels) archivedPanels.Delete(panel.Id);
                Check(archivedPanels.ResetSummary() == new AiResetSummary(0, 3, 0),
                    "reset summarizes every stored project even with no surviving card");
                File.WriteAllText(shortcut, "new shortcut at the destination");
                Check(archivedPanels.ResetAll()?.Contains("已有") == true && archiveStore.Read().Archive!.Length == 3 &&
                    File.Exists(archivedShortcut.StoredPath) && File.ReadAllText(shortcut) == "new shortcut at the destination",
                    "reset shows the conflict inline and preserves the archived and replacement files");
                File.Delete(shortcut);
                Check(archivedPanels.ResetAll() is null && archiveStore.Read().Archive!.Length == 0 &&
                    File.ReadAllText(document) == "document payload" && File.Exists(shortcut) && Directory.Exists(directory),
                    "reset returns all orphaned originals without requiring any partition");
            }
            var pendingMoves = archive.Prepare(archivedPlan.Groups.SelectMany(group => group.Items));
            archiveStore.SaveState(archiveStore.Read() with { Pending = new(false, pendingMoves) });
            Directory.CreateDirectory(Path.GetDirectoryName(pendingMoves[0].StoredPath)!);
            File.Move(document, pendingMoves[0].StoredPath);
            var recoveredArchive = new DesktopArchive(archiveStore, desktop, archivePath);
            recoveredArchive.Load();
            Check(File.Exists(document) && !File.Exists(pendingMoves[0].StoredPath) && archiveStore.Read().Pending is null,
                "startup rolls back a simulated interrupted move before exposing the old components");
            var collisionMoves = recoveredArchive.Prepare(archivedPlan.Groups.SelectMany(group => group.Items));
            var destination = collisionMoves[1].StoredPath;
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.WriteAllText(destination, "unrelated");
            var conflictFailed = false;
            try { recoveredArchive.Apply([], collisionMoves); }
            catch (IOException) { conflictFailed = true; }
            Check(conflictFailed && File.Exists(document) && File.ReadAllText(destination) == "unrelated" && archiveStore.Read().Pending is null,
                "a colliding destination prevents the batch and preserves both files");
            var blockedMoves = recoveredArchive.Prepare(archivedPlan.Groups.SelectMany(group => group.Items));
            var blockedFailed = false;
            using (File.Open(shortcut, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try { recoveredArchive.Apply([], blockedMoves); }
                catch (IOException) { blockedFailed = true; }
            }
            Check(blockedFailed && File.Exists(document) && File.Exists(shortcut) &&
                !File.Exists(blockedMoves[0].StoredPath) && archiveStore.Read().Pending is null,
                "a locked source rolls back the earlier rename and clears the transaction");

            var other = new DesktopPanel(Guid.NewGuid(), "另一个分区", []);
            archiveStore.Save([manual with { Paths = [shortcut] }, other with { Paths = [shortcut] }]);
            using (var shortcuts = new DesktopPanels(this, false, new DesktopArchive(archiveStore, desktop, archivePath)))
            {
                shortcuts.Start();
                var first = shortcuts.Board!.Cards[0];
                var second = shortcuts.Board.Cards[1];
                var intake = new DataObject(DataFormats.FileDrop, new[] { shortcut });
                Check(shortcuts.Drop(first, intake, null), "dropping a legacy desktop reference archives the actual shortcut");
                var archived = archiveStore.Read().Archive!.Single();
                Check(!File.Exists(shortcut) && File.ReadAllText(archived.StoredPath) == "synthetic shortcut bytes" &&
                    archiveStore.Load().All(panel => panel.Paths.SequenceEqual([archived.StoredPath])),
                    "desktop drop preserves shortcut contents and retargets other references");
                File.WriteAllText(shortcut, "unrelated replacement");
                Check(!shortcuts.ReturnShortcutToDesktop(first, archived.StoredPath) &&
                    File.ReadAllText(shortcut) == "unrelated replacement" && File.Exists(archived.StoredPath) &&
                    archiveStore.Load()[0].Paths.SequenceEqual([archived.StoredPath]),
                    "a conflicting desktop drop preserves the file, reference and archive record");
                File.Delete(shortcut);
                Check(shortcuts.ReturnShortcutToDesktop(first, archived.StoredPath) &&
                    File.ReadAllText(shortcut) == "synthetic shortcut bytes" && !File.Exists(archived.StoredPath) &&
                    archiveStore.Read().Archive!.Length == 0 && archiveStore.Read().Pending is null &&
                    archiveStore.Load().All(panel => panel.Paths.Length == 0),
                    "dragging a stored shortcut home clears all references and restores the original only once");
                Check(shortcuts.AddReference(first.PanelId, shortcut) is null && shortcuts.AddReference(second.PanelId, shortcut) is null &&
                    shortcuts.ReturnShortcutToDesktop(second, shortcut) && File.Exists(shortcut) &&
                    archiveStore.Load().All(panel => panel.Paths.Length == 0),
                    "dragging out a legacy reference keeps the desktop shortcut and clears both references");
            }

            var sharedDesktop = Directory.CreateDirectory(Path.Combine(moveRoot, "Shared desktop fixture")).FullName;
            var sharedShortcut = Path.Combine(sharedDesktop, "多人可用.lnk");
            File.WriteAllText(sharedShortcut, "shared shortcut bytes");
            var externalFile = Path.Combine(moveRoot, "外部文件.txt");
            File.WriteAllText(externalFile, "external fixture");
            var oldSmart = new DesktopPanel(Guid.NewGuid(), "旧智能分区", [sharedShortcut, document]) { AiManaged = true };
            var oldEmpty = new DesktopPanel(Guid.NewGuid(), "旧空分区", []) { AiManaged = true };
            var mixed = new DesktopPanel(Guid.NewGuid(), "混合智能分区", [externalFile, sharedShortcut]) { AiManaged = true };
            archiveStore.Save([manual with { Paths = [] }, oldSmart, oldEmpty, mixed]);
            using (var cleanup = new DesktopPanels(this, false, new DesktopArchive(archiveStore, desktop, archivePath, sharedDesktop)))
            {
                cleanup.Start();
                Check(cleanup.Panels.Select(panel => panel.Id).SequenceEqual([manual.Id, mixed.Id]) &&
                    archiveStore.Load().Last().Paths.SequenceEqual([externalFile]) && File.Exists(document) &&
                    File.ReadAllText(sharedShortcut) == "shared shortcut bytes",
                    "upgrading legacy data cleans public and stale personal aliases and prunes empty smart cards without touching originals");
                var sharedPlan = new AiDesktopPanelPlan([new("共享", [new("shared", "共享", sharedShortcut)])], 0);
                var card = cleanup.Board!.Cards[0];
                Check(cleanup.Apply(sharedPlan) == DesktopPanels.SharedDesktopNotice &&
                    cleanup.AddReference(card.PanelId, sharedShortcut) == DesktopPanels.SharedDesktopNotice &&
                    !cleanup.Drop(card, new DataObject(DataFormats.FileDrop, new[] { sharedShortcut }), null) &&
                    archiveStore.Load().All(panel => !panel.Paths.Contains(sharedShortcut)),
                    "a shared desktop icon cannot recreate duplicates through AI, path entry, or drag-and-drop");
                Check(cleanup.Apply(new AiDesktopPanelPlan([new("新归属", [new("external", "外部", externalFile)])], 0)) is null &&
                    archiveStore.Load().Select(panel => panel.Name).SequenceEqual([manual.Name, "新归属"]) &&
                    File.ReadAllText(externalFile) == "external fixture",
                    "reorganizing prunes an emptied smart group while preserving empty manual groups and unrelated originals");
                var sharedDocument = Path.Combine(sharedDesktop, "普通共享文件.txt");
                File.WriteAllText(sharedDocument, "keep shared document");
                Check(cleanup.SetIncludeSharedDesktop(true) is null && archiveStore.Read().IncludeSharedDesktop &&
                    cleanup.CanArchiveShared(sharedShortcut) && !cleanup.CanArchiveShared(sharedDocument) &&
                    cleanup.AddPaths(manual.Id, [sharedShortcut], archiveDesktopShortcuts: false, sharedConfirmed: false) is not null &&
                    File.Exists(sharedShortcut), "shared opt-in persists and still requires a confirmed shortcut move");
                var publicPlan = new AiDesktopPanelPlan([new("已收纳公用快捷方式",
                    [new("shared", "多人可用", sharedShortcut, AiCandidateAction.Archive)])], 0);
                Check(cleanup.Apply(publicPlan) is null && !File.Exists(sharedShortcut),
                    "an approved AI plan archives a public desktop shortcut without leaving a second icon");
                var entry = cleanup.ArchiveItems.Single();
                Check(File.ReadAllText(entry.StoredPath) == "shared shortcut bytes" && entry.OriginalPath == sharedShortcut &&
                    cleanup.Panels.Count(panel => panel.Paths.Contains(entry.StoredPath)) == 1 && File.Exists(sharedDocument),
                    "public shortcut archive keeps the original public location and one working panel reference");
                File.WriteAllText(sharedShortcut, "unrelated replacement shortcut");
                Check(cleanup.RestoreArchive([entry])?.Contains("已有") == true &&
                    File.ReadAllText(sharedShortcut) == "unrelated replacement shortcut" && File.Exists(entry.StoredPath),
                    "public restore rejects a name conflict and keeps both files");
                File.Delete(sharedShortcut);
                Check(cleanup.SetIncludeSharedDesktop(false) is null && cleanup.RestoreArchive([entry]) is null &&
                    File.ReadAllText(sharedShortcut) == "shared shortcut bytes" && !File.Exists(entry.StoredPath) &&
                    cleanup.Panels.All(panel => !panel.Paths.Contains(entry.StoredPath) && !panel.Paths.Contains(sharedShortcut)),
                    "disabling future intake still permits restore to Public Desktop and removes the panel alias");
                Check(cleanup.SetIncludeSharedDesktop(true) is null &&
                    cleanup.AddPaths(manual.Id, [sharedShortcut], archiveDesktopShortcuts: false, sharedConfirmed: true) is null &&
                    !File.Exists(sharedShortcut) && File.Exists(cleanup.ArchiveItems.Single().StoredPath),
                    "confirmed manual intake also archives the original shared shortcut");
            }
            using (var reopened = new DesktopPanels(this, false, new DesktopArchive(archiveStore, desktop, archivePath, sharedDesktop)))
            {
                reopened.Start();
                Check(reopened.IncludeSharedDesktop && reopened.ArchiveItems.Single().OriginalPath == sharedShortcut &&
                    reopened.ResetAll() is null && File.Exists(sharedShortcut) && reopened.Panels.Length == 0,
                    "restart preserves shared settings and one-click reset restores the public shortcut");
                var candidates = AiCandidates.Collect([sharedShortcut], [], [], Path.Exists);
                AiDesktopPanelPlan? confirmed = null;
                var editor = new OrganizeView(EmptySnapshot(), [], null, new AiSettingsFile(null), true, candidates)
                {
                    CanArchiveShared = reopened.CanArchiveShared,
                    ApplyPlan = plan => { confirmed = plan; return null; }
                };
                try
                {
                    editor.Intent.Text = "把公用桌面的合成快捷方式加入工具分区";
                    editor.AnalyzeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    editor.PreviewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(editor.PreviewWarning.Text.Contains("所有账户") && editor.PreviewWarning.Text.Contains("1 个公用桌面") &&
                        confirmed is null && File.Exists(sharedShortcut), "AI preview describes the shared impact before any move");
                    editor.ConfirmButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(confirmed?.Moves.Single().Path == sharedShortcut,
                        "confirmed AI preview classifies a selected public shortcut as a real archive operation");
                }
                finally { editor.Dispose(); }
            }
            var interruptedShared = new DesktopArchive(archiveStore, desktop, archivePath, sharedDesktop);
            interruptedShared.Load();
            var pendingShared = interruptedShared.Prepare([sharedShortcut]);
            archiveStore.SaveState(archiveStore.Read() with { Pending = new(false, pendingShared) });
            Directory.CreateDirectory(Path.GetDirectoryName(pendingShared[0].StoredPath)!);
            File.Move(sharedShortcut, pendingShared[0].StoredPath);
            interruptedShared.Load();
            Check(File.Exists(sharedShortcut) && !File.Exists(pendingShared[0].StoredPath) && archiveStore.Read().Pending is null,
                "startup rolls back a recorded shared move that can be restored with current permissions");
            var shellLink = Path.Combine(moveRoot, "测试 Windows 搬移.url");
            var shellMoved = Path.Combine(sharedDesktop, Path.GetFileName(shellLink));
            File.WriteAllText(shellLink, "[InternetShortcut]\r\nURL=https://example.invalid/\r\n");
            SharedShortcutMove.Move(0, shellLink, shellMoved);
            Check(!File.Exists(shellLink) && File.ReadAllText(shellMoved).Contains("example.invalid"),
                "Windows Shell moves the synthetic shortcut file itself via the file operation callback");
            File.WriteAllText(shellLink, "separate file");
            var shellConflict = false;
            try { SharedShortcutMove.Move(0, shellLink, shellMoved); }
            catch (IOException) { shellConflict = true; }
            Check(shellConflict && File.ReadAllText(shellLink) == "separate file" && File.ReadAllText(shellMoved).Contains("example.invalid"),
                "Windows Shell wrapper protects a conflicting destination");
            var panelRoot = Path.Combine(folder, $"desktop-panels-{Guid.NewGuid():N}");
            var firstPanel = new DesktopPanel(Guid.NewGuid(), "课程", []);
            var secondPanel = new DesktopPanel(Guid.NewGuid(), "工具", []);
            var store = new DesktopPanelStore(panelRoot);
            Directory.CreateDirectory(panelRoot);
            File.WriteAllText(Path.Combine(panelRoot, "desktop-panels.json"), JsonSerializer.Serialize(new
            {
                Version = 1,
                Panels = new[] { firstPanel, secondPanel }.Select((panel, index) => new
                {
                    panel.Id, panel.Name, panel.Paths, Left = 40 + 400 * index, Top = 70, StackId = firstPanel.Id
                })
            }));
            Check(store.Load().Select(panel => panel.Id).SequenceEqual([firstPanel.Id, secondPanel.Id]),
                "obsolete position and stack fields in saved panels do not affect loading or order");
            using (var panels = new DesktopPanels(this, panelRoot, nativeDesktop: false))
            {
                panels.Start();
                var board = panels.Board!;
                var views = board.Cards;
                var first = views.Single(window => window.PanelId == firstPanel.Id);
                var second = views.Single(window => window.PanelId == secondPanel.Id);
                var sampleFile = Path.GetFullPath(Path.Combine(panelRoot, "测试任务.txt"));
                File.WriteAllText(sampleFile, "synthetic");
                var fileIcon = await DesktopFileIcons.GetAsync(sampleFile);
                var folderIcon = await DesktopFileIcons.GetAsync(Path.GetDirectoryName(sampleFile)!);
                Check(fileIcon.Image is { IsFrozen: true, PixelWidth: > 0 } && folderIcon.Image is { IsFrozen: true, PixelWidth: > 0 },
                    "Windows Shell returns shareable icons for a local file and folder");
                var external = new DataObject(DataFormats.FileDrop, new[] { sampleFile });
                Check(panels.DropEffect(external, DragDropEffects.Move) == DragDropEffects.None &&
                    panels.DropEffect(external, DragDropEffects.Move | DragDropEffects.Copy) == DragDropEffects.Copy,
                    "desktop panels never return the external file move effect");
                Check(panels.Drop(first, external, null) && !panels.Drop(first, external, null) &&
                    store.Load()[0].Paths.SequenceEqual([sampleFile]), "external drop saves one normalized reference");
                Check(panels.MoveReference(first.PanelId, second, sampleFile, null) &&
                    store.Load()[0].Paths.Length == 0 && store.Load()[1].Paths.SequenceEqual([sampleFile]),
                    "one atomic save moves the reference between panels");
                Check(panels.Add(second, [Path.GetFullPath(Path.Combine(panelRoot, "另一个任务.txt"))]) &&
                    panels.MoveReference(second.PanelId, second, sampleFile, null) &&
                    store.Load()[1].Paths.Last() == sampleFile, "reordering a reference persists");
                panels.Remove(second, sampleFile);
                Check(File.ReadAllText(sampleFile) == "synthetic" && !store.Load()[1].Paths.Contains(sampleFile),
                    "removing a reference preserves the original file");
                var bulk = new AiDesktopPanelPlan(Enumerable.Range(1, 32).Select(i =>
                    new AiPanelGroup($"分区 {i}", [new($"i{i}", $"文件 {i}", $@"C:\SmartDesktop-Demo\file-{i}.txt")])).ToArray(), 0);
                Check(panels.Apply(bulk) is null && store.Load().Length == 34 && board.Cards.Count == 34,
                    "all 32 suggested groups get independent cards on the desktop");
                Check(panels.Apply(bulk) is null && store.Load().Length == 34 &&
                    store.Load().Single(panel => panel.Id == firstPanel.Id).Name == "课程",
                    "reapplying preserves manual cards without duplicates");
                var saved = store.Load();
                board.Place(new Rect(0, 0, 1300, 720));
                board.Sync(saved.Take(1).ToArray());
                Check(board.Cards.Count == 1 && ReferenceEquals(board.Cards[0], first),
                    "the sole group is its own card");
                board.Sync(saved.Take(3).ToArray());
                Check(board.Columns == 2 && board.Cards.Count == 3 &&
                    Grid.GetColumn(board.Cards[0]) == 0 && Grid.GetColumn(board.Cards[1]) == 2 && Grid.GetRow(board.Cards[2]) == 1,
                    "three groups appear together in row order across two columns");
                board.Place(new Rect(0, 0, 800, 540));
                Check(board.Columns == 1 && board.Cards.Select(Grid.GetRow).SequenceEqual([0, 1, 2]),
                    "narrow work area wraps to one column in the saved order");
                board.Sync(saved.Select((panel, i) => i == 0 ? panel with
                {
                    Paths = Enumerable.Range(0, 25).Select(n => Path.Combine(panelRoot, $"file-{n}.txt")).ToArray()
                } : panel).ToArray());
                board.UpdateLayout();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Check(board.BoardScroll.ScrollableHeight > 0 && board.Cards.Count == 34 && board.Cards.Last().PanelName == "分区 32",
                    "all 34 cards remain available below the viewport");
                async Task Wheel(UIElement element, int delta)
                {
                    element.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = Mouse.PreviewMouseWheelEvent });
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                if (SystemParameters.WheelScrollLines != 0)
                {
                    await Wheel(first.PanelTitle, -120);
                    Check(board.BoardScroll.VerticalOffset > 0, "wheel on a title scrolls the entire board down");
                    await Wheel(first.PanelTitle, 120);
                    Check(board.BoardScroll.VerticalOffset == 0, "wheel in the opposite direction returns to the top");
                    var inner = (ScrollViewer)first.ItemsList.Template.FindName("TileScroll", first.ItemsList);
                    await Wheel(inner, -12);
                    Check(inner.VerticalOffset > 0 && board.BoardScroll.VerticalOffset == 0, "a high-resolution wheel delta scrolls the card first");
                    inner.ScrollToBottom();
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    await Wheel(inner, -120);
                    Check(board.BoardScroll.VerticalOffset > 0, "wheel over a card continues to the board at its scroll boundary");
                }
                panels.MoveCard(first, 1);
                Check(store.Load()[1].Id == firstPanel.Id && board.Cards[1].PanelId == firstPanel.Id,
                    "card order is saved and updated immediately");
                var third = board.Cards[2];
                Check(panels.InsertCard(first, third.PanelId, after: true) &&
                    store.Load().Take(3).Select(panel => panel.Id).SequenceEqual([second.PanelId, third.PanelId, first.PanelId]),
                    "a drop inserts a partition in sequence without changing its items");
                board.Place(new Rect(0, 0, 1300, 720));
                panels.ResizeCard(third, wide: true, height: 245);
                board.UpdateLayout();
                Check(store.Load()[1] is { Wide: true, ContentHeight: 245 } && Grid.GetColumnSpan(third) == 3 &&
                    Math.Abs(third.ItemsList.ActualHeight - 245) <= 1 && Grid.GetRow(third) < Grid.GetRow(first),
                    "custom height and double-width span lay out without overlaps");
                board.Place(new Rect(0, 0, 800, 540));
                Check(Grid.GetColumnSpan(third) == 1 && store.Load()[1].Wide,
                    "narrow work area fits a wide card without rewriting its width preference");
                await Click(board.EdgeHandle);
                await Task.Delay(280);
                Check(!board.IsExpanded && !store.Read().KeepBoardOpen && board.ActualWidth <= 35 && board.Cards.Count == 34,
                    "the edge button collapses the board to its handle while preserving all cards");
                Check(!board.Topmost && !store.Read().KeepBoardOnTop &&
                    panels.SetKeepBoardOnTop(true) is null && board.Topmost && store.Read().KeepBoardOnTop,
                    "old data defaults to the normal desktop layer and changing topmost saves immediately");
            }
            using (var reopened = new DesktopPanels(this, panelRoot, nativeDesktop: false))
            {
                reopened.Start();
                var board = reopened.Board!;
                Check(board.Topmost && reopened.KeepBoardOnTop, "reopened side handle starts in the saved topmost layer");
                Check(!board.IsExpanded && board.Cards[2].PanelId == firstPanel.Id &&
                    board.Cards[1].Wide && board.Cards[1].ItemsList.MinHeight == 245,
                    "reloading restores edge state, partition order and per-card dimensions");
                await Click(board.EdgeHandle);
                Check(board.IsExpanded && store.Read().KeepBoardOpen && board.Cards.Count == 34,
                    "clicking the collapsed handle pins all cards open and saves the preference");
                Check(reopened.SetKeepBoardOnTop(false) is null && !board.Topmost && !store.Read().KeepBoardOnTop,
                    "turning topmost off returns the whole board to normal and saves the preference");
            }

            await VerifyDesktopWidgetsAsync(folder, Check, Click);

            // ---------- 单窗口：分区页与同页命名 ----------
            Check(Page == "分区" && PanelsPage.Visibility == Visibility.Visible &&
                OrganizePage.Visibility == Visibility.Collapsed && SettingsPage.Visibility == Visibility.Collapsed,
                "the management window opens on the partition page with the other pages hidden");
            Check(PanelsEmpty.Visibility == Visibility.Visible && PanelsSummary.Text.Contains("当前没有分区"),
                "an empty partition page explains the current state");
            Check(!ExistingPanelsMenu.IsExpanded && !ArchivedItemsMenu.IsExpanded && !PanelList.IsVisible &&
                !ArchiveList.IsVisible && ExistingPanelsHeading.Text == "现有分区（0）" && ArchiveHeading.Text == "已收纳项目（0）",
                "both management menus start collapsed and display their counts");
            var archiveMenu = (System.Windows.Automation.Provider.IExpandCollapseProvider)
                new System.Windows.Automation.Peers.ExpanderAutomationPeer(ArchivedItemsMenu)
                    .GetPattern(System.Windows.Automation.Peers.PatternInterface.ExpandCollapse)!;
            archiveMenu.Expand();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Check(ArchiveEmpty.IsVisible, "the archive menu exposes its empty state on expand");
            archiveMenu.Collapse();
            Check(ResetSummaryText.Text.Contains("没有分区") && !RestoreAllButton.IsEnabled,
                "reset summary and archive restore stay disabled while nothing exists");
            Check(Equals(NewPanelButton.Content, "新建分区") && NewPanelButton.IsEnabled,
                "the primary create action is a partition command");
            await Capture($"{folder}/01-panels-empty.png");

            await Click(NewPanelButton);
            Check(NamePanel.Visibility == Visibility.Visible && NameBox.IsKeyboardFocusWithin &&
                NameLabel.Text.Contains("新建分区"), "create opens an in-page name bar with focus in the field");
            NameBox.Text = "   ";
            Check(ConfirmName() is null && NamePanel.Visibility == Visibility.Collapsed &&
                _desktopPanels.Panels.Length == 0, "a blank name cancels without creating a partition");
            await Click(NewPanelButton);
            NameBox.Text = "课程";
            Check(ConfirmName() is null, "a valid name commits from the same page");
            var 课程 = _desktopPanels.Panels.Single();
            Check(课程.Name == "课程" && PanelList.Items.Count == 1 && PanelsEmpty.Visibility == Visibility.Collapsed &&
                _desktopPanels.Board!.Cards.Single().PanelName == "课程",
                "the new partition appears in the list and as a desktop card");
            await Click(NewPanelButton);
            NameBox.Text = "工具";
            Check(ConfirmName() is null, "a second partition can be created without leaving the page");
            await Click(NewPanelButton);
            NameBox.Text = "资料";
            Check(ConfirmName() is null, "a third partition is accepted");
            Check(_desktopPanels.Panels.Select(p => p.Name).SequenceEqual(["课程", "工具", "资料"]),
                "list order follows the save order");
            Check(PanelsSummary.Text.Contains("共 3 个分区") && PanelList.Items.Count == 3,
                "the page summarises how many partitions exist and how they are ordered");
            Check(ExistingPanelsHeading.Text == "现有分区（3）" && !PanelList.IsVisible,
                "new partitions update the collapsed header without opening the menu");
            Check(ResetSummaryText.Text.Contains("将移除 3 个分区"),
                "reset summary counts the partitions that a one-click reset would remove");
            await Capture($"{folder}/02-panels-created.png");
            ExistingPanelsMenu.IsExpanded = true;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Check(PanelList.IsVisible, "expanding the partitions menu makes the management list available");

            // 改名、顺序与删除都在同一页完成。
            BeginRename(课程.Id);
            Check(NamePanel.Visibility == Visibility.Visible && NameBox.Text == "课程" && NameLabel.Text.Contains("重命名"),
                "rename reuses the in-page bar with the current name prefilled");
            NameBox.Text = "课程资料";
            Check(ConfirmName() is null && _desktopPanels.Panels[0].Name == "课程资料" &&
                _desktopPanels.Board!.Cards[0].PanelName == "课程资料",
                "renaming updates the same partition and its card");
            Check(_desktopPanels.Move(课程.Id, 1) is null &&
                _desktopPanels.Panels.Select(p => p.Name).SequenceEqual(["工具", "课程资料", "资料"]),
                "moving a partition persists the new order");
            RefreshPanels();
            Check(_desktopPanels.Board!.Cards[1].PanelName == "课程资料",
                "the desktop card order follows the saved order after a move");
            Check(_desktopPanels.Move(课程.Id, -1) is null &&
                _desktopPanels.Panels.Select(p => p.Name).SequenceEqual(["课程资料", "工具", "资料"]),
                "moving back restores the earlier order");
            Check(_desktopPanels.Create("   ") is not null || _desktopPanels.Panels.Length == 3,
                "the store rejects a blank partition name before it reaches the list");
            Check(_desktopPanels.Rename(Guid.NewGuid(), "序号外") is not null,
                "renaming a partition that no longer exists reports instead of silently passing");
            DeletePanel(_desktopPanels.Panels.Single(p => p.Name == "资料").Id);
            Check(ConfirmOpen && _desktopPanels.Panels.Length == 3,
                "deleting a partition asks inside the page instead of opening a dialog");
            Check(Confirm() is null && !ConfirmOpen && _desktopPanels.Panels.Select(p => p.Name).SequenceEqual(["课程资料", "工具"]) &&
                PanelList.Items.Count == 2, "deleting a partition removes only its card and references");
            Check(!ConfirmOpen, "the in-page confirmation bar closes after the action runs");
            await Capture($"{folder}/03-panels-managed.png");

            await VerifyPartitionAppearanceAsync(folder, Check, Click);

            // ---------- 页面切换、设置与教程 ----------
            await Click(OrganizeNav);
            Check(Page == "智能整理" && OrganizePage.Visibility == Visibility.Visible &&
                OrganizeIntro.Visibility == Visibility.Visible && OrganizeStateText.Text.Contains("开始整理"),
                "the organizing page explains the entry action before anything is scanned");
            Check(StartOrganizeButton.IsEnabled, "the organizing entry is enabled without a prior scan");
            await Capture($"{folder}/04-organize-intro.png");
            await Click(SettingsNav);
            Check(Page == "设置" && SettingsPage.Visibility == Visibility.Visible &&
                StorageText.Text.Contains("演示模式") && AiStateText.Text.Contains("演示模式"),
                "the settings page reports where data lives and why no model is needed in demo mode");
            var topmostToggle = (System.Windows.Automation.Provider.IToggleProvider)
                new System.Windows.Automation.Peers.CheckBoxAutomationPeer(KeepBoardOnTopBox)
                    .GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle)!;
            topmostToggle.Toggle();
            Check(_desktopPanels.Board is { Topmost: true }, "the topmost setting is actionable through the checkbox");
            topmostToggle.Toggle();
            Check(_desktopPanels.Board is { Topmost: false }, "the checkbox can turn topmost off again");
            await Capture($"{folder}/05-settings.png");
            await Click(PanelsNav);
            Check(Page == "分区" && PanelsPage.Visibility == Visibility.Visible,
                "the navigation returns to the partition page");
            ExistingPanelsMenu.IsExpanded = false;

            GuideButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Check(GuideOpen && GuideTitle.Text == "重启后继续显示桌面分区" && !GuideBackButton.IsEnabled &&
                GuideBody.Text.Contains("收纳") && GuideHint.Text.Contains("SmartDesktop.App.exe") &&
                GuideAutoStartButton.Visibility == Visibility.Collapsed, "the guide first explains restart and manual recovery without writing startup settings in demo mode");
            GuideNext();
            Check(GuideTitle.Text == "桌面分区" && GuideBackButton.IsEnabled &&
                GuideBody.Text.Contains("滚轮"), "the second step explains the desktop board");
            GuideNext();
            Check(GuideTitle.Text == "新建与整理" && GuideBackButton.IsEnabled && GuideHint.Text.Contains("模型连接"),
                "the guide explains creating partitions and the model consent boundary");
            GuideBack();
            Check(GuideTitle.Text == "桌面分区" && GuideBackButton.IsEnabled, "the guide can step backwards");
            GuideNext();
            GuideNext();
            Check(GuideTitle.Text == "预览与确认" && GuideBody.Text.Contains("编辑方案"),
                "the guide describes the three-step organizing flow");
            GuideNext();
            Check(GuideTitle.Text == "恢复与退出" && Equals(GuideNextButton.Content, "开始使用"),
                "the final guide step covers the one-click reset");
            await Capture($"{folder}/06-guide.png");
            GuideNext();
            Check(!GuideOpen, "finishing the guide closes the overlay without leaving the page");

            // 最小尺寸下主操作仍在窗口内。
            Width = MinWidth;
            Height = MinHeight;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Click(NewPanelButton);
            var nameBounds = NameConfirmButton.TransformToAncestor(this).TransformBounds(new Rect(NameConfirmButton.RenderSize));
            Check(nameBounds.Bottom <= ActualHeight && nameBounds.Right <= ActualWidth,
                "the naming bar stays inside the minimum window size");
            Check(VisualTreeHelper.GetDpi(this).DpiScaleX >= 1.0, "layout is measured against the current DPI scale");
            await Capture($"{folder}/07-min-size.png");
            NameBox.Text = "窄屏";
            Check(ConfirmName() is null && _desktopPanels.Panels.Length == 3, "naming still works at the minimum size");
            Width = 1000;
            Height = 680;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Capture($"{folder}/08-normal-size.png");

            // ---------- 一键取消全部分区 ----------
            var resetPanels = _desktopPanels.Panels.Length;
            Check(_desktopPanels.ResetSummary().Panels == resetPanels,
                "reset summary is computed from the live partition set");
            Check(ResetAll() && ConfirmOpen && _desktopPanels.Create("确认后新增") is null &&
                Confirm()?.Contains("重新确认") == true && _desktopPanels.Panels.Length == resetPanels + 1,
                "a partition added after the reset summary is not silently removed by an old confirmation");
            Check(ResetAll() && ConfirmOpen, "cancel-all asks inside the page instead of opening a dialog");
            Check(Confirm() is null, "confirming in the page cancels every partition");
            Check(_desktopPanels.Panels.Length == 0 && _desktopPanels.Board is null &&
                PanelList.Items.Count == 0 && PanelsEmpty.Visibility == Visibility.Visible,
                "cancel-all removes the cards and leaves the page empty");
            Check(ResetSummaryText.Text.Contains("没有分区"), "reset summary returns to the empty wording");
            await Capture($"{folder}/09-after-reset.png");

            // ---------- 智能整理：同一窗口内三步走完 ----------
            var aiSession = new DemoSession();
            await using (aiSession)
            {
                var aiHost = new MainWindow(aiSession)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowInTaskbar = false
                };
                aiHost.Show();
                try
                {
                    await aiSession.Workspace.ScanAsync();
                    var source = aiSession.Workspace.Snapshot!;
                    await aiHost.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    // 入口按钮由该窗口自己的忙保护驱动，不能借用外层窗口的局部 Click。
                    aiHost.OpenModelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await aiHost._pendingOperation;
                    await aiHost.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var editor = aiHost._organize ?? throw new InvalidOperationException("整理页没有在同一窗口内打开。");
                    Check(aiHost.Page == "智能整理" && aiHost.OrganizeHost.Visibility == Visibility.Visible &&
                        ReferenceEquals(aiHost.OrganizeHost.Content, editor),
                        "organizing opens inside the management window instead of a second window");
                    Check(editor.SettingsPanel.Visibility == Visibility.Visible &&
                        Equals(editor.ConsentNotice.Foreground, editor.FindResource("Ink")),
                        "opening model settings first stays inside the same management window");
                    editor.Address.Text = "http://127.0.0.1:8310/v1";
                    editor.ModelName.Text = "synthetic-consent";
                    editor.ConsentBox.IsChecked = true;
                    Check(editor.ConsentBox.IsChecked == true, "clicking the consent checkbox leaves it checked");
                    editor.GrantButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(aiHost._aiSettings.Load()?.Consent?.NoticeVersion == ModelOrganizer.NoticeVersion,
                        "granting consent saves the current data notice without sending a request");
                    aiHost.MinWidth = 500;
                    aiHost.MinHeight = 420;
                    aiHost.Width = 620;
                    aiHost.Height = 480;
                    await aiHost.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Check(Grid.GetRow(editor.ConsentCard) == 1 && Grid.GetColumn(editor.ConsentCard) == 0,
                        "model connection and consent stack vertically in a narrow management window");
                    await aiHost.Capture($"{folder}/10-model-connection-narrow.png");
                    aiHost.Width = 1000;
                    aiHost.Height = 680;
                    editor.ShowChoose();
                    await aiHost.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Check(editor.Step1Panel.Visibility == Visibility.Visible &&
                        editor.IconsGrid.Items.Count > 0 && editor.SourceSummary.Text.Contains("个候选"),
                        "returning from model settings shows freshly scanned candidates");
                    var known = source.Items.First(item => item.Movable);
                    var nodes = AiCandidates.Collect([document], [new("手动", [document, shortcut], false)], [], Path.Exists);
                    var candidateView = new OrganizeView(source with { Items = [known] }, [], null,
                        new AiSettingsFile(null), false, nodes, new Dictionary<string, string> { [known.ItemId] = document });
                    try
                    {
                        var rows = candidateView.IconsGrid.Items.OfType<OrganizeView.IconRow>().ToArray();
                        Check(rows.Length == 2 && rows.Single(row => row.Path == document).Item?.ItemId == known.ItemId,
                            "a desktop project already referenced in a panel maps to one scanned row");
                    }
                    finally { candidateView.Dispose(); }
                    editor.Intent.Text = "刷新后保留我的整理要求";
                    var excluded = editor.IconsGrid.Items.OfType<OrganizeView.IconRow>().First(row => row.Included);
                    excluded.Included = false;
                    var selection = editor.IncludedKeys();
                    editor.InvalidateObservation();
                    editor.RefreshCandidatesButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await aiHost._pendingOperation;
                    editor = aiHost._organize ?? throw new InvalidOperationException("候选没有刷新。");
                    Check(editor.AnalyzeButton.IsEnabled && editor.Intent.Text == "刷新后保留我的整理要求" &&
                        editor.IncludedKeys().SetEquals(selection),
                        "refreshing stale candidates restores actionability and keeps intent and selected items");
                    editor.IconsGrid.Items.OfType<OrganizeView.IconRow>()
                        .Single(row => row.SelectionKey == excluded.SelectionKey).Included = true;
                    await editor.ExerciseDemoAsync();
                    var cards = aiHost._desktopPanels.Board?.Cards;
                    Check(cards?.Any(card => card.PanelName == "已改名的工具组") == true &&
                        aiSession.Shell.WriteCalls == 0 && aiSession.Coordinator.Plan is null,
                        "confirmed groups create desktop cards with the edited name and make no shell writes");
                    Check(aiSession.Workspace.Snapshot?.Fingerprint == source.Fingerprint,
                        "creating components leaves the real desktop positions untouched");
                    Check(aiHost._organize is null && aiHost.Page == "分区" &&
                        aiHost._desktopPanels.Panels.Length > 0,
                        "applying a plan returns to the partition page with the new cards");
                }
                finally
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    aiHost.Closed += (_, _) => closed.TrySetResult();
                    aiHost.Close();
                    await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
                }
            }

            // ---------- 关闭等待与实例租约 ----------
            var releaseWrite = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var windowClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var closingSession = new DemoSession();
            var closingWindow = new MainWindow(closingSession)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowInTaskbar = false
            };
            closingWindow.Closed += (_, _) => windowClosed.TrySetResult();
            closingWindow.Show();
            closingWindow.Start(() => releaseWrite.Task);
            closingWindow.Close();
            try
            {
                Check(closingWindow._closing && !closingWindow._released && !windowClosed.Task.IsCompleted,
                    "close waits while a tracked operation is incomplete");
            }
            finally { releaseWrite.TrySetResult(); }
            await windowClosed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Check(closingWindow._released && closingSession.Shell.WriteCalls == 0, "close releases session without scheduling writes");

            Check(!StartupOptions.Parse([]).Mock, "launch without arguments selects production");
            Check(StartupOptions.Parse(["--mock"]).Mock && StartupOptions.Parse(["--ui-self-test"]).Mock,
                "development entry points explicitly select synthetic adapters");
            Check(StartupOptions.Parse(["--autostart"]) is { AutoStart: true, Mock: false },
                "Windows sign-in uses the native background launch path");
            var conflictingAutoStart = false;
            try { StartupOptions.Parse(["--autostart", "--mock"]); }
            catch (ArgumentException) { conflictingAutoStart = true; }
            Check(conflictingAutoStart, "synthetic launch cannot act as the Windows sign-in startup entry");
            var registryPath = $@"Software\SmartDesktop.SelfTest.{Guid.NewGuid():N}";
            using (var registry = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.CurrentUser,
                Microsoft.Win32.RegistryView.Default))
            {
                try
                {
                    var testExecutable = Path.GetFullPath(Path.Combine(folder, "空格 试用", "SmartDesktop.App.exe"));
                    var registration = new WindowsAutoStart(registry, registryPath, testExecutable);
                    Check(registration.Read() == (false, false), "automatic startup is opt-in");
                    AutoStartRegistration = registration;
                    ShowGuide();
                    Check(GuideAutoStartButton.IsVisible && Equals(GuideNextButton.Content, "稍后，下一步") &&
                        StartupReminder.Visibility == Visibility.Collapsed, "first-use guide offers an opt-in without flagging an empty archive");
                    await Click(GuideNextButton);
                    Check(registration.Read() == (false, false), "choosing later continues without registering startup");
                    GuideBack();
                    await Click(GuideAutoStartButton);
                    Check(GuideAutoStartStatus.IsVisible && AutoStartBox.IsChecked == true && GuideOpen &&
                        GuideAutoStartButton.Visibility == Visibility.Collapsed, "enabling from the guide updates settings and confirms inline");
                    using (var savedKey = registry.OpenSubKey(registryPath))
                        Check(savedKey?.GetValue("SmartDesktop") as string == $"\"{testExecutable}\" --autostart" &&
                            registration.Read() == (true, true), "startup registration quotes paths with spaces and non-ASCII characters");
                    var moved = new WindowsAutoStart(registry, registryPath, Path.Combine(folder, "新路径", "SmartDesktop.App.exe"));
                    Check(moved.Read() == (true, false), "a moved executable detects its stale registration");
                    CloseGuide();
                    var archivedSource = ArchiveList.ItemsSource;
                    ArchiveList.ItemsSource = new[] { new ArchiveRow(new(document, shortcut), DesktopItemAvailability.Read(shortcut)) };
                    AutoStartRegistration = moved;
                    RefreshAutoStart();
                    Check(StartupReminder.IsVisible && Equals(ReminderAutoStartButton.Content, "更新自启动路径") &&
                        StartupReminderText.Text.Contains("SmartDesktop.App.exe"), "an archive with a stale startup path shows a recovery hint and one-click repair");
                    await Click(ReminderAutoStartButton);
                    Check(moved.Read() == (true, true) && StartupReminder.Visibility == Visibility.Collapsed,
                        "repairing auto-start uses the current app and clears the archive reminder");
                    AutoStartBox.IsChecked = false;
                    Check(registration.Read() == (false, false) && StartupReminder.IsVisible &&
                        Equals(ReminderAutoStartButton.Content, "开启登录自启动"), "disabling startup removes registration and reopens the archive reminder");
                    ArchiveList.ItemsSource = archivedSource;
                    AutoStartRegistration = null;
                    RefreshAutoStart();
                }
                finally { registry.DeleteSubKey(registryPath, throwOnMissingSubKey: false); }
            }
            var runningFolder = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
            Check(DesktopArchive.IsRunningAppPath(runningFolder) &&
                !DesktopArchive.IsRunningAppPath(runningFolder + "-other"),
                "the current app folder stays out of desktop moves without excluding similarly named folders");
            var appFolderBlocked = false;
            try { archive.Prepare([runningFolder]); }
            catch (IOException error) when (error.Message == DesktopArchive.RunningAppNotice) { appFolderBlocked = true; }
            Check(appFolderBlocked, "the archive refuses to prepare a move that would move the running app folder");
            var leaseName = $"Local\\SmartDesktop.SelfTest.{Guid.NewGuid():N}";
            using (var lease = NativeInstanceLease.TryAcquire(leaseName))
            {
                Check(lease is not null, "first instance owns the Windows mutex");
                Check(await Task.Run(() =>
                {
                    using var contender = NativeInstanceLease.TryAcquire(leaseName);
                    return contender is null;
                }), "concurrent instance cannot acquire the same mutex");
            }
            using (var reopened = NativeInstanceLease.TryAcquire(leaseName))
                Check(reopened is not null, "normal exit allows a new instance to acquire the mutex");

            // ---------- DPAPI、授权与模型设置文件 ----------
            var settingsRoot = Path.Combine(folder, $"ai-settings-{Guid.NewGuid():N}");
            var settingsStore = new AiSettingsFile(settingsRoot);
            const string syntheticKey = "synthetic-dpapi-test-key";
            var profile = new ModelProfile(new Uri("https://example.invalid/v1/"),
                ModelProtocol.OpenAi, "synthetic", ModelOutput.JsonObject);
            var consent = new ModelConsent(profile.BaseUri.AbsoluteUri, profile.Protocol,
                ModelOrganizer.NoticeVersion, DateTimeOffset.UtcNow);
            settingsStore.Save(new SavedAiSettings(1, profile.BaseUri.AbsoluteUri, profile.Protocol,
                profile.Model, profile.Output, AiSettingsFile.Protect(syntheticKey), consent));
            var loaded = new AiSettingsFile(settingsRoot).Load()!;
            Check(ModelOrganizer.IsAuthorized(profile, loaded.Consent) &&
                AiSettingsFile.Unprotect(loaded.ProtectedKey!) == syntheticKey &&
                !File.ReadAllText(Path.Combine(settingsRoot, "ai-settings.json")).Contains(syntheticKey),
                "Windows user can reopen encrypted model credentials and consent without plaintext on disk");
            settingsStore.Save(loaded with { Consent = null, ProtectedKey = null });
            Check(!ModelOrganizer.IsAuthorized(profile, new AiSettingsFile(settingsRoot).Load()!.Consent),
                "revoked consent remains revoked when settings reopen");

            // ---------- P0 链仍在 Mock 上端到端可跑 ----------
            Directory.CreateDirectory("artifacts/phase-03-a-ui");
            await using (var chain = new DemoSession())
            {
                var code = await NativeChain.RunAsync(chain, "artifacts/phase-03-a-ui/chain-mock.json", TextWriter.Null);
                Check(code == 0, "mock P0 chain scan→classify→preview→confirm→restore→refusals passes");
            }

            Check(bindingErrors.Messages.Count == 0, "no WPF binding errors");
            File.WriteAllText($"{folder}/report.json", JsonSerializer.Serialize(new
            {
                evidence = "Offscreen WPF routed controls and bindings; Mock only; not physical keyboard, real desktop gates or human review",
                passed = checks.Count, checks, bindingErrors = bindingErrors.Messages,
                runtime = Environment.Version.ToString(), capturedAtUtc = DateTimeOffset.UtcNow
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingErrors); }
    }

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Messages { get; } = [];
        public override void Write(string? message) { if (!string.IsNullOrWhiteSpace(message)) Messages.Add(message); }
        public override void WriteLine(string? message) => Write(message);
    }
}
