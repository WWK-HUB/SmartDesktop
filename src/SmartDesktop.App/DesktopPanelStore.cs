using System.IO;
using System.Text.Json;

namespace SmartDesktop.App;

internal sealed record DesktopPanel(Guid Id, string Name, double Left, double Top, string[] Paths)
{
    public bool AiManaged { get; init; }
    public Guid? StackId { get; init; }
}

internal sealed class DesktopPanelStore(string? root)
{
    internal const int MaxPanels = 4096;
    internal const int MaxItems = 1024;
    private const int MaxBytes = 16 * 1024 * 1024;
    private sealed record Document(int Version, DesktopPanel[] Panels);

    internal DesktopPanel[] Load()
    {
        if (root is null) return [];
        try
        {
            using var file = File.OpenRead(Path.Combine(root, "desktop-panels.json"));
            if (file.Length > MaxBytes) throw new InvalidDataException();
            var document = JsonSerializer.Deserialize<Document>(file);
            if (document is not { Version: 1, Panels.Length: <= MaxPanels } ||
                document.Panels.DistinctBy(panel => panel?.Id).Count() != document.Panels.Length ||
                document.Panels.Any(panel => panel is not { Name.Length: > 0 and <= 48, Paths.Length: <= MaxItems } ||
                    panel.Id == Guid.Empty || !double.IsFinite(panel.Left) || !double.IsFinite(panel.Top) ||
                    panel.Paths.Any(path => LocalPath(path) is null) ||
                    panel.Paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != panel.Paths.Length))
                throw new InvalidDataException();
            return document.Panels;
        }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
    }

    internal void Save(DesktopPanel[] panels)
    {
        if (root is null) return;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(1, panels));
        if (bytes.Length > MaxBytes) throw new IOException("分区设置已达到容量上限。");
        Directory.CreateDirectory(root);
        var staging = Path.Combine(root, $".panels-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(staging, FileMode.CreateNew, FileAccess.Write))
            {
                file.Write(bytes);
                file.Flush(flushToDisk: true);
            }
            var path = Path.Combine(root, "desktop-panels.json");
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    File.Move(staging, path, overwrite: true);
                    break;
                }
                catch (IOException error) when (attempt < 3 && (error.HResult & 0xffff) is 5 or 32 or 33)
                {
                    Thread.Sleep(30 * (attempt + 1));
                }
                catch (UnauthorizedAccessException) when (attempt < 3 && File.Exists(path))
                {
                    Thread.Sleep(30 * (attempt + 1));
                }
            }
        }
        finally
        {
            if (File.Exists(staging)) File.Delete(staging);
        }
    }

    internal static string? LocalPath(string? path)
    {
        if (path is null || path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            path[2] is not ('\\' or '/') || path.AsSpan(2).Contains(':')) return null;
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)); }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
        catch (PathTooLongException) { return null; }
    }
}
