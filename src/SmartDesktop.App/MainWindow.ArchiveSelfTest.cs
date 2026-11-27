using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SmartDesktop.Application;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private async Task VerifyDesktopDataSafetyAsync(string evidence, Action<bool, string> check)
    {
        var root = Directory.CreateDirectory(Path.GetFullPath(Path.Combine(evidence, $"data-safety-{Guid.NewGuid():N}"))).FullName;
        var desktop = Directory.CreateDirectory(Path.Combine(root, "Desktop")).FullName;
        var shared = Directory.CreateDirectory(Path.Combine(root, "Public Desktop")).FullName;
        var documents = Directory.CreateDirectory(Path.Combine(root, "Documents")).FullName;
        var settings = Path.Combine(root, "AppData");
        var store = new DesktopPanelStore(settings);
        var legacy = DesktopArchive.StorageDirectory(settings, desktop)!;
        var library = new DesktopRecoveryLibrary(documents);
        DesktopArchive NewArchive() => new(store, desktop, legacy, shared, defaultRecoveryParent: documents);
        var document = Write(desktop, "课程.txt", "course payload");
        var project = Directory.CreateDirectory(Path.Combine(desktop, "开发项目")).FullName;
        _ = Write(project, "源文件.txt", "source payload");
        var program = Write(desktop, "独立程序.exe", "standalone payload");
        var shortcut = Write(desktop, "浏览器.url", "[InternetShortcut]\r\nURL=https://example.invalid/\r\n");
        var sharedShortcut = Write(shared, "全体使用.lnk", "public shortcut");
        var panel = new DesktopPanel(Guid.NewGuid(), "工具", [shortcut]);
        store.Save([panel]);
        var archive = NewArchive();
        using (var panels = new DesktopPanels(this, false, archive))
        {
            panels.Start();
            var malformed = new AiDesktopPanelPlan([new("错误",
                [new("1", "课程", document, AiCandidateAction.Archive)])], 0);
            check(panels.Apply(malformed) is not null && File.ReadAllText(document) == "course payload" && !Directory.Exists(legacy),
                "the execution boundary rejects an archive action for a real file");
            check(panels.AddPaths(panel.Id, [project], [project]) is not null && Directory.Exists(project),
                "manual confirmation cannot archive a folder or executable");
            var examples = new[] { document, project, program, sharedShortcut, shortcut };
            var candidateSet = AiCandidates.Collect(examples, [], [], Path.Exists);
            AiDesktopPanelPlan? confirmed = null;
            var editor = new OrganizeView(EmptySnapshot(), [], null, new AiSettingsFile(null), true, candidateSet)
            {
                CanArchiveShortcut = panels.CanArchiveShortcut,
                IsSharedShortcut = panels.IsOnSharedDesktop,
                ApplyPlan = plan => { confirmed = plan; return null; }
            };
            try
            {
                editor.Intent.Text = "按用途整理这些测试项目";
                editor.AnalyzeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                editor.PreviewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                check(editor.PreviewCounts.Text.Contains("移出桌面的快捷方式 1 项") &&
                    editor.PreviewWarning.Text.Contains("保留在原路径") && File.Exists(shortcut),
                    "AI preview distinguishes a protected shortcut move from ordinary references");
                editor.ConfirmButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                check(confirmed is not null && panels.Apply(confirmed) is null &&
                    confirmed.Moves.Single().Path == shortcut && panels.ArchiveItems.Length == 1,
                    "a mixed AI preview archives only the confirmed personal shortcut");
            }
            finally { editor.Dispose(); }
            var entry = panels.ArchiveItems.Single();
            check(!File.Exists(shortcut) && File.Exists(entry.StoredPath) && File.Exists(library.BackupPath(entry)) &&
                DesktopVerifiedCopy.Matches(entry.StoredPath, entry.BackupHash!) &&
                DesktopVerifiedCopy.Matches(library.BackupPath(entry), entry.BackupHash!) &&
                !Directory.Exists(legacy) && store.Read().Recovery?.Parent == documents,
                "shortcut intake persists two checked copies outside AppData and records the recovery location");
            check(File.ReadAllText(document) == "course payload" && File.Exists(program) && Directory.Exists(project) &&
                File.Exists(sharedShortcut) && panels.Panels.SelectMany(item => item.Paths).Count(path => examples.Contains(path)) == 4,
                "desktop documents, source directories, executables and default public shortcuts stay in place");
            check(panels.AddPaths(panel.Id, [program, project], []) is null &&
                File.Exists(program) && Directory.Exists(project), "manual references preserve the same original paths");
            check(panels.SetKeepBoardOnTop(true) is null && panels.SaveAppearance(new(0x456789, 28, 10)) is null,
                "layout preferences share the external board manifest after enabling recovery");
        }
        Directory.Move(settings, settings + "-removed");
        archive = NewArchive();
        archive.Load();
        var kept = archive.Items.Single();
        check(File.Exists(document) && Directory.Exists(project) && archive.KeepBoardOnTop &&
            archive.Appearance.Rgb == 0x456789 && archive.Panels.SelectMany(item => item.Paths).Contains(document) &&
            File.Exists(kept.StoredPath), "cleared AppData does not lose desktop documents, protected shortcuts, or their partition references");

        var copyPath = library.BackupPath(kept);
        Directory.Move(library.Working, library.Working + "-removed");
        var unavailable = await DesktopFileIcons.GetAsync(kept.StoredPath);
        check(unavailable is { Availability.Access: DesktopItemAccess.Missing, Image: null } &&
            archive.RepairShortcuts() == 1 && DesktopVerifiedCopy.Matches(kept.StoredPath, kept.BackupHash!),
            "a removed working archive is rebuilt from the independently verified shortcut backup");
        File.Delete(copyPath);
        _ = archive.RepairShortcuts();
        check(DesktopVerifiedCopy.Matches(copyPath, kept.BackupHash!), "missing backup is recreated from a matching working copy");
        var authentic = File.ReadAllBytes(copyPath);
        File.Delete(kept.StoredPath);
        File.WriteAllText(copyPath, "unrelated data");
        check(archive.RepairShortcuts() == 0 && !File.Exists(kept.StoredPath) && File.Exists(copyPath),
            "tampered backup is not published in the desktop partition");
        File.WriteAllBytes(copyPath, authentic);
        _ = archive.RepairShortcuts();

        using (var panels = new DesktopPanels(this, false, archive))
        {
            panels.Start();
            check(panels.AddReference(panel.Id, sharedShortcut) is null && File.Exists(sharedShortcut) && !panels.CanArchiveShortcut(sharedShortcut),
                "adding a public item by path works as a reference without opting into public moves");
            check(panels.SetIncludeSharedDesktop(true) is null && panels.CanArchiveShortcut(sharedShortcut) &&
                panels.AddPaths(panel.Id, [sharedShortcut], [sharedShortcut]) is null && !File.Exists(sharedShortcut),
                "explicit manual confirmation archives a public shortcut after its backup is available");
            var later = Write(desktop, "另一个.lnk", "another shortcut");
            check(panels.AddPaths(panel.Id, [later], [later]) is null, "a second protected shortcut can be added to an active manifest");
            var gone = panels.ArchiveItems.Single(item => item.OriginalPath == later);
            File.Delete(gone.StoredPath);
            File.Delete(library.BackupPath(gone));
            File.WriteAllText(shortcut, "same name, different file");
            check(!panels.CanArchiveShortcut(shortcut), "a recreated same-name desktop shortcut is not archived over an active record");
            var partial = panels.RestoreAllAvailable(cancelPanels: true);
            check(partial.Completed == 1 && partial.Issues.Length == 2 && File.ReadAllText(shortcut) == "same name, different file" &&
                File.ReadAllText(sharedShortcut) == "public shortcut" && panels.ArchiveItems.Length == 2 && panels.Panels.Length > 0,
                "one conflict and one missing item do not block other restores or clear unresolved records");
            File.Delete(shortcut);
            var owner = panels.Panels.Single(item => item.Paths.Contains(kept.StoredPath));
            var card = panels.Board!.Cards.Single(item => item.PanelId == owner.Id);
            check(panels.ReturnShortcutToDesktop(card, kept.StoredPath) && File.ReadAllBytes(shortcut).SequenceEqual(authentic) &&
                !File.Exists(kept.StoredPath) && File.Exists(library.BackupPath(kept)),
                "dragging a protected shortcut home restores it once and leaves the independent backup");
        }

        var blocked = Write(desktop, "拦截.lnk", "keep this shortcut");
        var current = library.Store.Read();
        var preparing = archive.Prepare([blocked]);
        var staged = preparing.Single();
        _ = Write(Directory.CreateDirectory(Path.GetDirectoryName(library.BackupPath(staged))!).FullName,
            Path.GetFileName(staged.StoredPath), "collision in backup storage");
        var rejected = false;
        try { archive.Apply(archive.Panels, preparing); }
        catch (IOException) { rejected = true; }
        check(rejected && File.ReadAllText(blocked) == "keep this shortcut" && !File.Exists(staged.StoredPath) &&
            library.Store.Read().Pending is null && library.Store.Read().Archive!.Length == current.Archive!.Length,
            "a backup write or verification failure exits before removing anything from the desktop");

        var locked = Write(desktop, "占用.lnk", "still busy");
        var lockedBatch = archive.Prepare([blocked, locked]);
        var moveFailed = false;
        using (File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try { archive.Apply(archive.Panels, lockedBatch); }
            catch (IOException) { moveFailed = true; }
        }
        check(moveFailed && File.ReadAllText(blocked) == "keep this shortcut" && File.ReadAllText(locked) == "still busy" &&
            lockedBatch.All(item => !File.Exists(item.StoredPath)) && library.Store.Read().Pending is null,
            "a locked shortcut in the middle of a batch rolls back moves that have already completed");

        var inFlight = archive.Prepare([blocked]).Single();
        DesktopVerifiedCopy.Publish(blocked, library.BackupPath(inFlight), inFlight.BackupHash);
        library.Save(library.Store.Read() with { Pending = new(false, [inFlight], [inFlight.BackupHash]) });
        Directory.CreateDirectory(Path.GetDirectoryName(inFlight.StoredPath)!);
        File.Move(blocked, inFlight.StoredPath);
        File.Delete(inFlight.StoredPath);
        Directory.Move(settings, settings + "-again");
        archive = NewArchive();
        archive.Load();
        check(File.ReadAllText(blocked) == "keep this shortcut" && !File.Exists(inFlight.StoredPath) && library.Store.Read().Pending is null,
            "an interrupted move is recovered using the durable intent and verified backup after AppData removal");

        var missingReturn = archive.Items.Single();
        library.Save(library.Store.Read() with { Pending = new(true, [missingReturn], [missingReturn.BackupHash]) });
        var unresolved = false;
        try { NewArchive().Load(); }
        catch (IOException) { unresolved = true; }
        check(unresolved && library.Store.Read().Pending is not null && library.Store.Read().Archive!.Contains(missingReturn),
            "an interrupted restore with no surviving copy keeps the durable journal for manual recovery");
        var rebuilt = Write(desktop, "found-backup.txt", "another shortcut");
        DesktopVerifiedCopy.Publish(rebuilt, library.BackupPath(missingReturn), missingReturn.BackupHash);
        var reconnected = NewArchive();
        reconnected.Load();
        check(library.Store.Read().Pending is null && File.Exists(missingReturn.StoredPath) &&
            !File.Exists(missingReturn.OriginalPath), "reopening after replacing the backup safely rolls back the interrupted restore");

        await VerifyLegacyMigrationAsync(root, check);
        var longFolder = Directory.CreateDirectory(Path.Combine(root, new string('a', 170), new string('b', 170))).FullName;
        var folderIcon = await DesktopFileIcons.GetAsync(longFolder);
        check(longFolder.Length >= 260 && folderIcon is { Availability.Kind: DesktopItemKind.Folder, Image.IsFrozen: true },
            "an existing long-path folder still uses the Windows folder icon");

        var shellLink = Write(root, "测试 Windows 搬移.url", "[InternetShortcut]\r\nURL=https://example.invalid/\r\n");
        var shellMoved = Path.Combine(shared, Path.GetFileName(shellLink));
        SharedShortcutMove.Move(0, shellLink, shellMoved);
        check(!File.Exists(shellLink) && File.ReadAllText(shellMoved).Contains("example.invalid"),
            "Windows Shell moves a synthetic shortcut via the file-operation callback");
        File.WriteAllText(shellLink, "separate file");
        var shellConflict = false;
        try { SharedShortcutMove.Move(0, shellLink, shellMoved); }
        catch (IOException) { shellConflict = true; }
        check(shellConflict && File.ReadAllText(shellLink) == "separate file" && File.ReadAllText(shellMoved).Contains("example.invalid"),
            "Windows Shell wrapper preserves both files on a conflict");
    }

    private static async Task VerifyLegacyMigrationAsync(string root, Action<bool, string> check)
    {
        var desktop = Directory.CreateDirectory(Path.Combine(root, "旧桌面")).FullName;
        var documents = Directory.CreateDirectory(Path.Combine(root, "自选位置")).FullName;
        var local = Path.Combine(root, "旧应用数据");
        var store = new DesktopPanelStore(local);
        var legacy = DesktopArchive.StorageDirectory(local, desktop)!;
        var assets = new DesktopRecoveryLibrary(documents);
        ArchivedDesktopItem Entry(string name, bool makeFolder, string? payload)
        {
            var folder = Directory.CreateDirectory(Path.Combine(legacy, Guid.NewGuid().ToString("N"))).FullName;
            var stored = Path.Combine(folder, name);
            if (makeFolder)
            {
                var nested = Directory.CreateDirectory(Path.Combine(stored, "子目录")).FullName;
                _ = Write(nested, "代码.txt", payload!);
                Directory.CreateDirectory(Path.Combine(stored, "空目录"));
            }
            else if (payload is not null) File.WriteAllText(stored, payload);
            return new(Path.Combine(desktop, name), stored);
        }
        var project = Entry("旧项目", true, "old source");
        var conflict = Entry("同名.txt", false, "old document");
        var shortcut = Entry("旧快捷方式.lnk", false, "old shortcut");
        var missing = Entry("失联.txt", false, null);
        File.WriteAllText(conflict.OriginalPath, "new document");
        ArchivedDesktopItem[] entries = [project, conflict, shortcut, missing];
        var panel = new DesktopPanel(Guid.NewGuid(), "旧分区", [.. entries.Select(item => item.StoredPath)]);
        store.SaveState(new(1, [panel], Archive: entries));
        var archive = new DesktopArchive(store, desktop, legacy);
        archive.Load();
        var rejectedLocation = false;
        try { archive.ConfigureRecovery(local, import: false); }
        catch (IOException) { rejectedLocation = true; }
        check(rejectedLocation && store.Read().Recovery is null, "an AppData child cannot be chosen as the recovery directory");
        archive.ConfigureRecovery(documents, import: false);
        var result = await archive.MigrateLegacyAsync(entries);
        var protectedShortcut = archive.Items.Single(item => item.OriginalPath == shortcut.OriginalPath);
        check(result.Completed == 2 && result.Issues.Length == 2 && archive.Items.Contains(conflict) && archive.Items.Contains(missing) &&
            File.ReadAllText(conflict.OriginalPath) == "new document" && File.ReadAllText(conflict.StoredPath) == "old document",
            "legacy migration proceeds past a missing item and a conflict without overwriting either location");
        check(Directory.Exists(Path.Combine(project.OriginalPath, "空目录")) &&
            File.ReadAllText(Path.Combine(project.OriginalPath, "子目录", "代码.txt")) == "old source" &&
            Directory.Exists(project.StoredPath) && File.Exists(shortcut.StoredPath) &&
            DesktopVerifiedCopy.Matches(assets.BackupPath(protectedShortcut), protectedShortcut.BackupHash!) &&
            archive.Panels.Single().Paths.Contains(project.OriginalPath),
            "legacy project paths are relinked to verified copies and old shortcuts gain protected copies while old files remain");

        var alternative = Directory.CreateDirectory(Path.Combine(root, "另存位置")).FullName;
        var alternateFile = Path.Combine(alternative, Path.GetFileName(conflict.OriginalPath));
        DesktopVerifiedCopy.Publish(conflict.StoredPath, alternateFile);
        var retry = await archive.MigrateLegacyAsync([conflict], alternative);
        check(retry.Completed == 1 && archive.Panels.Single().Paths.Contains(alternateFile) &&
            File.ReadAllText(conflict.OriginalPath) == "new document", "retry recognizes a previously verified copy and can use an alternate location");
        Directory.Move(local, local + "-removed");
        var installed = new DesktopArchive(store, desktop, legacy);
        installed.Load();
        installed.ConfigureRecovery(documents, import: true);
        check(installed.Panels.Single().Id == panel.Id && installed.Items.Contains(missing) &&
            installed.Items.Any(item => item == protectedShortcut), "custom recovery import restores the layout and unresolved records after AppData removal");

        var manifest = assets.ManifestPath;
        File.Move(manifest, manifest + ".held");
        var saveFailed = false;
        try { installed.Save([]); }
        catch (IOException) { saveFailed = true; }
        check(saveFailed && installed.RecoveryUnavailable && !File.Exists(manifest) && installed.Panels.Single().Id == panel.Id,
            "a detached recovery manifest cannot be silently replaced with stale in-memory state");
    }

    private static string Write(string directory, string name, string payload)
    {
        var file = Path.Combine(directory, name);
        File.WriteAllText(file, payload);
        return file;
    }
}
