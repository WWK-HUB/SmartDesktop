using System.IO;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private static void VerifyUninstallRestoration(string evidence, Action<bool, string> check)
    {
        var root = Directory.CreateDirectory(Path.Combine(evidence, $"uninstall-{Guid.NewGuid():N}")).FullName;
        var desktop = Directory.CreateDirectory(Path.Combine(root, "Desktop")).FullName;
        var documents = Directory.CreateDirectory(Path.Combine(root, "Documents")).FullName;
        var noProgramFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var store = new DesktopPanelStore(Path.Combine(root, "Settings"));
        var archive = new DesktopArchive(store, desktop, null, defaultRecoveryParent: documents);
        archive.Load();
        var source = Write(documents, "报告.txt", "external user document");
        var project = Directory.CreateDirectory(Path.Combine(documents, "课程项目")).FullName;
        var shortcut = Write(desktop, "网页.url", "[InternetShortcut]\r\nURL=https://example.invalid/");
        var records = archive.Prepare([shortcut]);
        archive.Apply([new(Guid.NewGuid(), "课件", [source, project, records[0].StoredPath])], records);
        var conflict = Write(desktop, Path.GetFileName(shortcut), "new icon at destination");
        try
        {
            archive.RestoreForUninstall(noProgramFiles);
            check(false, "uninstall must refuse a conflicting original desktop item");
        }
        catch (IOException)
        {
            check(File.ReadAllText(conflict) == "new icon at destination" && archive.Items.Count == 1 &&
                archive.Panels.Length == 1 && !File.Exists(Path.Combine(desktop, "报告.txt.lnk")),
                "uninstall preflights collisions before exporting or dropping grouping");
        }
        File.Delete(conflict);
        var existing = Write(desktop, "报告.txt.lnk", "unrelated file with the preferred shortcut name");
        var result = archive.RestoreForUninstall(noProgramFiles);
        check(result == (1, 2) && File.Exists(shortcut) && archive.Items.Count == 0 && archive.Panels.Length == 0 &&
            File.ReadAllText(source) == "external user document" && Directory.Exists(project),
            "uninstall returns archived icons and creates shortcuts for external files and folders");
        check(File.ReadAllText(existing) == "unrelated file with the preferred shortcut name" &&
            File.Exists(Path.Combine(desktop, "报告.txt (SmartDesktop).lnk")) &&
            File.Exists(Path.Combine(desktop, "课程项目.lnk")) &&
            File.Exists(new DesktopRecoveryLibrary(documents).BackupPath(records[0])),
            "uninstall preserves an unrelated namesake and the verified shortcut backup");
        check(!DesktopLinkExport.Publish(source, desktop), "retry reuses a generated desktop shortcut instead of making duplicates");
    }
}
