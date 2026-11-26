using System.IO;

namespace SmartDesktop.App;

internal sealed class DesktopRecoveryLibrary
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    internal const string WorkingName = "SmartDesktop 收纳";
    internal const string BackupName = "SmartDesktop 恢复备份";

    internal DesktopRecoveryLibrary(string parent)
    {
        Parent = parent;
        Working = Path.Combine(parent, WorkingName);
        Backup = Path.Combine(parent, BackupName);
        Store = new DesktopPanelStore(Backup);
    }

    internal string Parent { get; }
    internal string Working { get; }
    internal string Backup { get; }
    internal string ManifestPath => Path.Combine(Backup, "desktop-panels.json");
    internal DesktopPanelStore Store { get; }

    internal static string? DefaultParent => DesktopPanelStore.LocalPath(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

    private static IEnumerable<string> AppDataDirectories =>
        new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData }
            .Select(folder => DesktopPanelStore.LocalPath(Environment.GetFolderPath(folder))).OfType<string>();

    internal static bool IsApplicationData(string path) => AppDataDirectories.Any(directory => Inside(path, directory));

    internal bool SameVolume(string path) => Paths.Equals(Path.GetPathRoot(Working), Path.GetPathRoot(path));

    internal void ValidateLocation(string? settings, string? desktop, string? shared)
    {
        foreach (var unavailable in AppDataDirectories.Concat(new[] { settings, desktop, shared }.OfType<string>()))
        {
            if (Inside(Working, unavailable) || Inside(Backup, unavailable) || Inside(unavailable, Working) || Inside(unavailable, Backup))
                throw new IOException("请选择应用数据和桌面以外的长期保存目录。");
        }
        if (!Directory.Exists(Parent))
            throw new IOException("请选择已存在的本机文件夹。");
        if (new DriveInfo(Path.GetPathRoot(Parent)!).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new IOException("恢复目录需位于可用的本机磁盘。");
        DesktopVerifiedCopy.CheckDirectories(Working);
        DesktopVerifiedCopy.CheckDirectories(Backup);
    }

    internal DesktopPanelState? Read()
    {
        DesktopVerifiedCopy.CheckDirectories(Backup);
        var state = Store.ReadIfPresent();
        if (state is not null && state is not { Version: 1, LibraryId: not null, Recovery: null })
            throw new IOException("恢复清单的格式无效。");
        if (state is { } snapshot)
        {
            foreach (var item in (snapshot.Archive ?? []).Concat(snapshot.Pending?.Items ?? []))
            {
                if (item.BackupHash is not null && !Paths.Equals(Path.GetDirectoryName(Path.GetDirectoryName(item.StoredPath)), Working))
                    throw new IOException("恢复清单引用了不同的收纳目录。请使用原位置。");
            }
        }
        return state;
    }

    internal void Save(DesktopPanelState state, bool create = false)
    {
        DesktopVerifiedCopy.CheckDirectories(Backup);
        Store.SaveState(state, createOnly: create, requireExisting: !create);
    }

    internal string BackupPath(ArchivedDesktopItem item) =>
        Path.Combine(Backup, "快捷方式", Path.GetFileName(Path.GetDirectoryName(item.StoredPath))!, Path.GetFileName(item.StoredPath));

    private static bool Inside(string path, string directory) => Paths.Equals(path, directory) ||
        path.StartsWith(Path.EndsInDirectorySeparator(directory) ? directory : directory + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
}
