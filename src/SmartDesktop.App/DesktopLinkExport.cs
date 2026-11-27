using System.IO;
using System.Runtime.InteropServices;

namespace SmartDesktop.App;

internal static class DesktopLinkExport
{
    internal static bool Publish(string source, string desktop)
    {
        var copyShortcut = DesktopArchive.IsShortcutFile(source);
        var label = copyShortcut ? Path.GetFileNameWithoutExtension(source) : Path.GetFileName(source);
        label = label.Length == 0 ? $"本地磁盘 {source[0]}" : label[..Math.Min(label.Length, 105)].TrimEnd(' ', '.');
        var extension = copyShortcut ? Path.GetExtension(source) : ".lnk";
        var hash = copyShortcut ? DesktopVerifiedCopy.HashFile(source) : null;
        dynamic? shell = null;
        try
        {
            if (!copyShortcut)
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!)!;
            for (var index = 0; index < 1000; index++)
            {
                var suffix = index switch { 0 => "", 1 => " (SmartDesktop)", _ => $" (SmartDesktop {index})" };
                var destination = Path.Combine(desktop, label + suffix + extension);
                if (DesktopArchive.Attributes(destination) is not null)
                {
                    if (hash is not null && DesktopVerifiedCopy.Matches(destination, hash) ||
                        shell is not null && LinksTo(shell, destination, source)) return false;
                    continue;
                }
                if (copyShortcut) DesktopVerifiedCopy.Publish(source, destination, hash);
                else CreateLink(shell!, source, destination);
                return true;
            }
            throw new IOException($"桌面上「{label}」的同名项目太多，无法安全创建快捷方式。");
        }
        finally
        {
            if (shell is object instance) Marshal.FinalReleaseComObject(instance);
        }
    }

    private static bool LinksTo(dynamic shell, string path, string source)
    {
        if (!DesktopVerifiedCopy.IsPlainFile(path)) return false;
        dynamic? link = null;
        try
        {
            link = shell.CreateShortcut(path);
            return string.Equals((string)link.TargetPath, source, StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrEmpty((string)link.Arguments);
        }
        catch (COMException) { return false; }
        finally { if (link is object instance) Marshal.FinalReleaseComObject(instance); }
    }

    private static void CreateLink(dynamic shell, string source, string destination)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"SmartDesktop-link-{Guid.NewGuid():N}");
        DesktopVerifiedCopy.CheckDirectories(folder);
        Directory.CreateDirectory(folder);
        var staging = Path.Combine(folder, "desktop.lnk");
        dynamic? link = null;
        try
        {
            link = shell.CreateShortcut(staging);
            link.TargetPath = source;
            link.WorkingDirectory = Directory.Exists(source) ? source : Path.GetDirectoryName(source);
            link.Save();
            if (!LinksTo(shell, staging, source)) throw new IOException("Windows 未能保存有效的快捷方式。");
            DesktopVerifiedCopy.Publish(staging, destination);
        }
        finally
        {
            if (link is object instance) Marshal.FinalReleaseComObject(instance);
            if (File.Exists(staging)) File.Delete(staging);
            Directory.Delete(folder);
        }
    }
}
