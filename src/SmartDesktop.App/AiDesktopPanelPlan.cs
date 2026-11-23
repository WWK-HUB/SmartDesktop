namespace SmartDesktop.App;

internal sealed record AiPanelItem(string Id, string Name, string Path, bool Archive = false);
internal sealed record AiPanelGroup(string Name, AiPanelItem[] Items)
{
    public int Count => Items.Length;
}
internal sealed record AiDesktopPanelPlan(AiPanelGroup[] Groups, int Omitted)
{
    internal int Count => Groups.Sum(group => group.Count);
}
