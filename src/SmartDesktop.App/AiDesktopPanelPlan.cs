using SmartDesktop.Application;

namespace SmartDesktop.App;

/// <summary>
/// Action 决定这一条在确认后做什么：搬入收纳、重新分组、只改引用或保持原状。
/// 默认是最保守的「只改引用」——没有明确判定为桌面直系子项时绝不搬文件。
/// </summary>
internal sealed record AiPanelItem(string Id, string Name, string Path,
    AiCandidateAction Action = AiCandidateAction.Reference, string? PreviousPanel = null)
{
    internal bool Archive => Action == AiCandidateAction.Archive;

    internal string Verb => Action switch
    {
        AiCandidateAction.Archive => "备份后移出桌面",
        AiCandidateAction.Regroup => "重新分组",
        AiCandidateAction.Reference => "引用",
        _ => "保持原状"
    };
}

internal sealed record AiPanelGroup(string Name, AiPanelItem[] Items)
{
    public int Count => Items.Length;
}

internal sealed record AiDesktopPanelPlan(AiPanelGroup[] Groups, int Omitted)
{
    internal int Count => Groups.Sum(group => group.Count);

    internal AiPanelItem[] Moves => [.. Groups.SelectMany(group => group.Items).Where(item => item.Archive)];
}
