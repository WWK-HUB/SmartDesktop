using System.IO;

namespace SmartDesktop.App;

internal enum DesktopItemKind { File, Folder, Shortcut }
internal enum DesktopItemAccess { Available, Missing, Inaccessible }

internal readonly record struct DesktopItemAvailability(DesktopItemAccess Access, DesktopItemKind Kind)
{
    internal bool Available => Access == DesktopItemAccess.Available;
    internal string? Message => Access switch
    {
        DesktopItemAccess.Missing => "项目已找不到",
        DesktopItemAccess.Inaccessible => "暂时无法访问",
        _ => null
    };

    internal static DesktopItemAvailability Read(string path)
    {
        var kind = KindFromPath(path);
        try
        {
            if (DesktopArchive.Attributes(path) is not { } attributes) return new(DesktopItemAccess.Missing, kind);
            return new(DesktopItemAccess.Available, attributes.HasFlag(FileAttributes.Directory) ? DesktopItemKind.Folder : kind);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new(DesktopItemAccess.Inaccessible, kind);
        }
    }

    internal static DesktopItemKind KindFromPath(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".url", StringComparison.OrdinalIgnoreCase) ? DesktopItemKind.Shortcut : DesktopItemKind.File;
    }
}
