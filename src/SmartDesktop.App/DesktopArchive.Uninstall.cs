using System.IO;

namespace SmartDesktop.App;

internal sealed partial class DesktopArchive
{
    internal (int Restored, int Created) RestoreForUninstall(IReadOnlySet<string> programFiles)
    {
        EnsureReady();
        if (desktop is null || !Directory.Exists(desktop)) throw new IOException("Windows 桌面目录暂不可用。");
        DesktopVerifiedCopy.CheckDirectories(desktop);
        var returning = new List<ArchivedDesktopItem>();
        var restoredPaths = new HashSet<string>(Paths);
        var toExport = new HashSet<string>(Paths);
        foreach (var item in Items)
        {
            ValidatePaths(item);
            var source = Attributes(item.StoredPath) is not null ? item.StoredPath :
                item.BackupHash is not null && _library is { } library && Attributes(library.BackupPath(item)) is not null
                    ? library.BackupPath(item) : null;
            if (source is null && item.ReplacementPath is { } replacement &&
                Path.Exists(replacement) && !programFiles.Contains(replacement))
            {
                toExport.Add(replacement);
                continue;
            }
            if (source is null) throw new IOException($"找不到「{Path.GetFileName(item.OriginalPath)}」的收纳文件或备份。请先重新关联。");
            RequireAvailable(source, item.OriginalPath, item.BackupHash is not null || IsOnSharedDesktop(item.OriginalPath));
            returning.Add(item);
            restoredPaths.Add(item.OriginalPath);
            restoredPaths.Add(item.StoredPath);
        }
        toExport.UnionWith(Panels.SelectMany(panel => panel.Paths));
        toExport.ExceptWith(restoredPaths);
        toExport.ExceptWith(programFiles);
        foreach (var path in toExport)
            if (!Path.Exists(path)) throw new IOException($"找不到「{Path.GetFileName(path)}」。请先重新关联此项目。");
        var created = 0;
        foreach (var path in toExport)
            if (!IsOnDesktop(path) && !IsOnSharedDesktop(path) && DesktopLinkExport.Publish(path, desktop)) created++;
        if (returning.Count > 0) Restore([], [.. returning]);
        else Save([]);
        return (returning.Count, created);
    }
}
