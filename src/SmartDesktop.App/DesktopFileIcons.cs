using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace SmartDesktop.App;

internal static class DesktopFileIcons
{
    private const uint Icon = 0x100;
    private const uint LinkOverlay = 0x8000;
    private const uint UseFileAttributes = 0x10;
    private const uint FileAttributeNormal = 0x80;
    private const uint FileAttributeDirectory = 0x10;
    private const uint Pidl = 0x8;
    internal readonly record struct Result(DesktopItemAvailability Availability, BitmapSource? Image);
    private sealed record Request(string Path, TaskCompletionSource<Result> Completion);
    private static readonly BlockingCollection<Request> Queue = new();
    private static readonly Lazy<Thread> Worker = new(StartWorker);

    internal static Task<Result> GetAsync(string path)
    {
        _ = Worker.Value;
        var result = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        Queue.Add(new(path, result));
        return result.Task;
    }

    private static Thread StartWorker()
    {
        var worker = new Thread(LoadIcons) { IsBackground = true, Name = "SmartDesktop Shell icons" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return worker;
    }

    private static void LoadIcons()
    {
        var com = CoInitializeEx(0, 2);
        var cache = new Dictionary<string, (DesktopItemKind Kind, BitmapSource Image, long ReadAt)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var request in Queue.GetConsumingEnumerable())
            {
                var availability = DesktopItemAvailability.Read(request.Path);
                BitmapSource? image = null;
                try
                {
                    if (!availability.Available) cache.Remove(request.Path);
                    else if (com >= 0)
                    {
                        var now = Environment.TickCount64;
                        if (cache.TryGetValue(request.Path, out var entry) && entry.Kind == availability.Kind && now - entry.ReadAt < 60_000)
                            image = entry.Image;
                        else
                        {
                            image = ReadIcon(request.Path, availability.Kind);
                            if (image is not null)
                            {
                                if (cache.Count >= 512) cache.Clear();
                                cache[request.Path] = (availability.Kind, image, now);
                            }
                        }
                    }
                }
                catch (Exception error) when (error is ArgumentException or ExternalException or IOException or InvalidOperationException)
                {
                    cache.Remove(request.Path);
                }
                request.Completion.SetResult(new(availability, image));
            }
        }
        finally
        {
            if (com >= 0) CoUninitialize();
        }
    }

    private static BitmapSource? ReadIcon(string path, DesktopItemKind kind)
    {
        var flags = kind == DesktopItemKind.Shortcut ? Icon | LinkOverlay : Icon;
        if (path.Length < 260 && Load(path, 0, flags) is { } actual) return actual;
        if (path.Length >= 260 && LoadLongPath(path, flags) is { } longPath) return longPath;
        if (kind == DesktopItemKind.Folder) return Load("folder", FileAttributeDirectory, Icon | UseFileAttributes);
        if (kind == DesktopItemKind.Shortcut) return null;
        return Load("item" + Path.GetExtension(path), FileAttributeNormal, Icon | UseFileAttributes);
    }

    private static BitmapSource? LoadLongPath(string path, uint flags)
    {
        var result = SHParseDisplayName(path, 0, out var idList, 0, out _);
        if (idList == 0) return null;
        try
        {
            if (result < 0) return null;
            _ = SHGetFileInfo(idList, 0, out var info, (uint)Marshal.SizeOf<ShellFileInfo>(), flags | Pidl);
            return ConvertIcon(info.Icon);
        }
        finally { Marshal.FreeCoTaskMem(idList); }
    }

    private static BitmapSource? Load(string path, uint attributes, uint flags)
    {
        _ = SHGetFileInfo(path, attributes, out var info, (uint)Marshal.SizeOf<ShellFileInfo>(), flags);
        return ConvertIcon(info.Icon);
    }

    private static BitmapSource? ConvertIcon(nint icon)
    {
        if (icon == 0) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally { _ = DestroyIcon(icon); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        internal nint Icon;
        internal int IconIndex;
        internal uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] internal string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] internal string TypeName;
    }

    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfo(string path, uint attributes, out ShellFileInfo info, uint size, uint flags);
    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfo(nint idList, uint attributes, out ShellFileInfo info, uint size, uint flags);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHParseDisplayName(string path, nint bindContext, out nint idList, uint mask, out uint attributes);

    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("ole32.dll")] private static extern int CoInitializeEx(nint reserved, uint mode);
    [DllImport("ole32.dll")] private static extern void CoUninitialize();
}
