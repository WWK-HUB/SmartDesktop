using System.IO;

namespace SmartDesktop.App;

internal enum PanelView { Grid, List }
internal enum PanelSort { Manual, Name, Recent, Type }
internal sealed record PanelItemUse(string Path, DateTimeOffset When);

internal static class PanelPresentation
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    internal static DesktopPanel Normalize(DesktopPanel panel)
    {
        if (panel.Pinned is null && panel.Recent is null && Enum.IsDefined(panel.View) && Enum.IsDefined(panel.Sort))
            return panel;
        var members = panel.Paths.ToHashSet(Paths);
        var pins = panel.Pinned?.Where(members.Contains).Distinct(Paths).ToArray();
        var recent = panel.Recent?.Where(item => item is { Path: not null } && members.Contains(item.Path))
            .OrderByDescending(item => item.When).DistinctBy(item => item.Path, Paths).ToArray();
        return panel with
        {
            View = Enum.IsDefined(panel.View) ? panel.View : PanelView.Grid,
            Sort = Enum.IsDefined(panel.Sort) ? panel.Sort : PanelSort.Manual,
            Pinned = pins is { Length: > 0 } ? pins : null,
            Recent = recent is { Length: > 0 } ? recent : null
        };
    }

    internal static DesktopPanel Retarget(DesktopPanel panel, IReadOnlyDictionary<string, string> destinations) => panel with
    {
        Paths = [.. panel.Paths.Select(path => destinations.GetValueOrDefault(path, path)).Distinct(Paths)],
        Pinned = panel.Pinned?.Select(path => destinations.GetValueOrDefault(path, path)).ToArray(),
        Recent = panel.Recent?.Select(item => item with { Path = destinations.GetValueOrDefault(item.Path, item.Path) }).ToArray()
    };

    internal static string Name(string path)
    {
        var name = Path.GetFileName(path);
        if (name.Length == 0) return path;
        return DesktopArchive.IsShortcutName(path) ? Path.GetFileNameWithoutExtension(name) : name;
    }

    internal static string[] Ordered(DesktopPanel panel)
    {
        if (panel.Sort == PanelSort.Manual && panel.Pinned is null) return panel.Paths;
        var pinned = (panel.Pinned ?? []).ToHashSet(Paths);
        var items = panel.Paths.OrderByDescending(pinned.Contains);
        var names = StringComparer.CurrentCultureIgnoreCase;
        return panel.Sort switch
        {
            PanelSort.Name => [.. items.ThenBy(Name, names)],
            PanelSort.Recent => RecentlyOpened(items, panel.Recent),
            PanelSort.Type => [.. items.ThenBy(TypeKey, names).ThenBy(Name, names)],
            _ => [.. items]
        };
    }

    private static string[] RecentlyOpened(IOrderedEnumerable<string> items, PanelItemUse[]? recent)
    {
        var byPath = (recent ?? []).ToDictionary(item => item.Path, item => item.When, Paths);
        return [.. items.ThenByDescending(path => byPath.GetValueOrDefault(path))];
    }

    private static string TypeKey(string path) => DesktopItemAvailability.Read(path).Kind switch
    {
        DesktopItemKind.Folder => "0",
        DesktopItemKind.Shortcut => "1",
        _ => $"2{Path.GetExtension(path)}"
    };
}
