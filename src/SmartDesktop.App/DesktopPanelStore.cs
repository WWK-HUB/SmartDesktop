using System.IO;
using System.Text.Json;

namespace SmartDesktop.App;

internal sealed record DesktopPanel(Guid Id, string Name, string[] Paths)
{
    public bool AiManaged { get; init; }
    public bool Wide { get; init; }
    public double? ContentHeight { get; init; }
}

internal sealed record ArchivedDesktopItem(string OriginalPath, string StoredPath);
internal sealed record DesktopArchiveTransaction(bool Returning, ArchivedDesktopItem[] Items);
internal sealed record DesktopPanelState(int Version, DesktopPanel[] Panels,
    ArchivedDesktopItem[]? Archive = null, DesktopArchiveTransaction? Pending = null, bool IncludeSharedDesktop = false,
    bool KeepBoardOpen = true, DesktopWidget[]? Widgets = null, Guid[]? BoardOrder = null, bool KeepBoardOnTop = false,
    PartitionAppearance? Appearance = null);

internal sealed class DesktopPanelStore(string? root)
{
    internal const int MaxPanels = 4096;
    internal const int MaxItems = 1024;
    private const int MaxBytes = 16 * 1024 * 1024;
    internal string? DataRoot => LocalPath(root);

    internal DesktopPanel[] Load() => Read().Panels;
    internal DesktopPanelState Read()
    {
        if (root is null) return new(1, []);
        try
        {
            using var file = File.OpenRead(Path.Combine(root, "desktop-panels.json"));
            if (file.Length > MaxBytes) throw new InvalidDataException();
            var document = JsonSerializer.Deserialize<DesktopPanelState>(file);
            if (document is not { Version: 1, Panels.Length: <= MaxPanels } ||
                document.Panels.DistinctBy(panel => panel?.Id).Count() != document.Panels.Length ||
                document.Panels.Any(panel => panel is not { Name.Length: > 0 and <= 48, Paths.Length: <= MaxItems } ||
                    panel.Id == Guid.Empty ||
                    panel.Paths.Any(path => LocalPath(path) is null) ||
                    panel.Paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != panel.Paths.Length))
                throw new InvalidDataException();
            ValidateArchive(document.Archive);
            if (document.Pending is { } pending)
            {
                if (pending.Items is not { Length: > 0 }) throw new InvalidDataException();
                ValidateArchive(pending.Items);
            }
            var ids = document.Panels.Select(panel => panel.Id).ToHashSet();
            var widgets = (document.Widgets ?? []).Where(widget => widget is { IsValid: true } && !ids.Contains(widget.Id))
                .DistinctBy(widget => widget.Id).DistinctBy(widget => widget.Kind).ToArray();
            var order = DesktopBoardOrder.Normalize(document.BoardOrder, document.Panels, widgets);
            var panels = document.Panels.ToDictionary(panel => panel.Id);
            return document with { Widgets = widgets, BoardOrder = order, Panels = [.. order.Where(panels.ContainsKey).Select(id => panels[id])] };
        }
        catch (FileNotFoundException) { return new(1, []); }
        catch (DirectoryNotFoundException) { return new(1, []); }
    }

    private static void ValidateArchive(ArchivedDesktopItem[]? rows)
    {
        if (rows is null) return;
        if (rows.Any(row => row is null || LocalPath(row.OriginalPath) is null || LocalPath(row.StoredPath) is null) ||
            rows.Select(row => row.StoredPath).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Length)
            throw new InvalidDataException();
    }

    internal void Save(DesktopPanel[] panels) => SaveState(new(1, panels));

    internal void SaveState(DesktopPanelState document)
        => SaveLocalJson("desktop-panels.json", document);

    internal void SaveLocalJson<T>(string name, T document)
    {
        if (root is null) return;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document);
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
            var path = Path.Combine(root, name);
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
