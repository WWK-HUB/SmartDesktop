namespace SmartDesktop.App;

internal sealed partial class DesktopPanels
{
    internal string? SetPresentation(Guid id, PanelView? view = null, PanelSort? sort = null)
        => UpdatePresentation(id, panel => panel with { View = view ?? panel.View, Sort = sort ?? panel.Sort });

    internal string? SetPinned(Guid id, string path, bool pinned) => UpdatePresentation(id, panel =>
    {
        if (!panel.Paths.Contains(path, Paths)) return panel;
        var current = panel.Pinned ?? [];
        if (current.Contains(path, Paths) == pinned) return panel;
        return panel with { Pinned = pinned ? [.. current, path] : [.. current.Where(item => !Paths.Equals(item, path))] };
    });

    internal string? RecordOpened(Guid id, string path, DateTimeOffset when) => UpdatePresentation(id, panel =>
    {
        if (!panel.Paths.Contains(path, Paths)) return panel;
        return panel with { Recent = [new(path, when), .. (panel.Recent ?? []).Where(item => !Paths.Equals(item.Path, path))] };
    });

    private string? UpdatePresentation(Guid id, Func<DesktopPanel, DesktopPanel> update)
    {
        var index = Array.FindIndex(_panels, panel => panel.Id == id);
        if (index < 0) return "分区已不存在。";
        var changed = update(_panels[index]);
        if (changed == _panels[index]) return null;
        var panels = (DesktopPanel[])_panels.Clone();
        panels[index] = changed;
        return SavePanels(panels, groupingChanged: false);
    }
}
