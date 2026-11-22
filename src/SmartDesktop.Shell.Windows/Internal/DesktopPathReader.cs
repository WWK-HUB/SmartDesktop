using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace SmartDesktop.Shell.Windows;

internal static class DesktopPathReader
{
    internal static string? FileSystemPathOrNull(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) &&
        !path.Any(char.IsControl) && path.Length <= 4096 ? path : null;

    internal static string? ReadTarget(string? path)
    {
        // Read the stored link target without Resolve, execution, UNC link loading or argument lookup.
        if (path is null || path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            !string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase))
            return null;
        object? link = null;
        try
        {
            if (new DriveInfo(Path.GetPathRoot(path)!).DriveType is not DriveType.Fixed)
                return null;
            if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                return null;
            link = new ShellLink();
            ((IPersistFile)link).Load(path, 0);
            var target = new StringBuilder(4096);
            return ((IShellLinkPath)link).GetPath(target, target.Capacity, IntPtr.Zero, 0x4) == 0
                ? FileSystemPathOrNull(target.ToString()) : null;
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
        finally
        {
            if (link is not null) Marshal.FinalReleaseComObject(link);
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkPath
    {
        [PreserveSig]
        int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int capacity, IntPtr findData, uint flags);
    }
}
