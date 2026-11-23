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
    private sealed record Request(string Path, TaskCompletionSource<BitmapSource?> Result);
    private static readonly BlockingCollection<Request> Queue = new();
    private static readonly Lazy<Thread> Worker = new(StartWorker);

    internal static Task<BitmapSource?> GetAsync(string path)
    {
        _ = Worker.Value;
        var result = new TaskCompletionSource<BitmapSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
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
        var cache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var request in Queue.GetConsumingEnumerable())
            {
                try
                {
                    if (!cache.TryGetValue(request.Path, out var image) && com >= 0)
                    {
                        image = ReadIcon(request.Path);
                        if (image is not null)
                        {
                            if (cache.Count >= 512) cache.Clear();
                            cache[request.Path] = image;
                        }
                    }
                    request.Result.SetResult(image);
                }
                catch (Exception error) when (error is ArgumentException or ExternalException or IOException or InvalidOperationException)
                {
                    request.Result.SetResult(null);
                }
            }
        }
        finally
        {
            if (com >= 0) CoUninitialize();
        }
    }

    private static BitmapSource? ReadIcon(string path)
    {
        var flags = Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase) ? Icon | LinkOverlay : Icon;
        if (path.Length < 260 && Load(path, 0, flags) is { } actual) return actual;
        return Load("item" + Path.GetExtension(path), FileAttributeNormal, Icon | UseFileAttributes);
    }

    private static BitmapSource? Load(string path, uint attributes, uint flags)
    {
        _ = SHGetFileInfo(path, attributes, out var info, (uint)Marshal.SizeOf<ShellFileInfo>(), flags);
        if (info.Icon == 0) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally { _ = DestroyIcon(info.Icon); }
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

    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("ole32.dll")] private static extern int CoInitializeEx(nint reserved, uint mode);
    [DllImport("ole32.dll")] private static extern void CoUninitialize();
}
