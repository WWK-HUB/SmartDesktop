namespace SmartDesktop.Application;

/// <summary>候选图标来自哪里。三处来源合并后必须能分辨，否则用户无法判断搬移风险。</summary>
public enum AiCandidateSource
{
    Desktop,
    Panel,
    Archive
}

/// <summary>预览里每一类动作必须分开显示：搬移文件、重新分组、只改引用、保持原状。</summary>
public enum AiCandidateAction
{
    Keep,
    Archive,
    Regroup,
    Reference
}

public enum AiCandidateFilter
{
    All,
    DesktopRemaining,
    InPanels
}

/// <summary>可参与智能整理的单个图标。Path 是分区应当引用的路径（已收纳项目指向收纳目录）。</summary>
public sealed record AiCandidate(
    string Id,
    string Name,
    string Path,
    AiCandidateSource Source,
    bool Archived,
    string? PanelName,
    string? ShortcutTarget,
    bool Selectable,
    string? Unavailable)
{
    public string? OriginalPath { get; init; }

    /// <summary>快捷方式按卡片习惯去掉扩展名；其余文件名原样保留。</summary>
    public static string NameOf(string path)
    {
        var name = System.IO.Path.GetFileName(path);
        return name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".url", StringComparison.OrdinalIgnoreCase)
            ? name[..^4]
            : name;
    }
}

public sealed record AiCandidatePanel(string Name, string[] Paths, bool AiManaged);

public sealed record AiCandidateArchive(string OriginalPath, string StoredPath);

public sealed record AiCandidateSet(AiCandidate[] Items, string[] PanelNames)
{
    public static readonly AiCandidateSet Empty = new([], []);

    public AiCandidate[] Filter(AiCandidateFilter filter) => filter switch
    {
        // 「桌面剩余」= 还在桌面、尚未进入任何分区的图标。
        AiCandidateFilter.DesktopRemaining => [.. Items.Where(item =>
            item.Source == AiCandidateSource.Desktop && !item.Archived && item.PanelName is null)],
        AiCandidateFilter.InPanels => [.. Items.Where(item => item.PanelName is not null)],
        _ => Items
    };
}

/// <summary>
/// 合并三处来源：桌面实际文件、已保存分区成员、收纳记录。同一路径只出现一次，
/// 但来源与是否已收纳全部保留，避免把已收纳文件当成桌面文件再搬一次。
/// </summary>
public static class AiCandidates
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    public static AiCandidateSet Collect(
        IReadOnlyList<string> desktopPaths,
        IReadOnlyList<AiCandidatePanel> panels,
        IReadOnlyList<AiCandidateArchive> archive,
        Func<string, bool>? exists = null)
    {
        var byPath = new Dictionary<string, AiCandidate>(Paths);

        foreach (var item in archive)
        {
            byPath[item.StoredPath] = new AiCandidate(
                item.StoredPath, AiCandidate.NameOf(item.OriginalPath), item.StoredPath,
                AiCandidateSource.Archive, Archived: true, PanelName: null, ShortcutTarget: null,
                Selectable: true, Unavailable: null) { OriginalPath = item.OriginalPath };
        }

        foreach (var panel in panels)
        {
            foreach (var path in panel.Paths)
            {
                if (byPath.TryGetValue(path, out var known))
                    byPath[path] = known with { PanelName = panel.Name };
                else
                    byPath[path] = new AiCandidate(
                        path, AiCandidate.NameOf(path), path, AiCandidateSource.Panel, Archived: false,
                        PanelName: panel.Name, ShortcutTarget: null, Selectable: true, Unavailable: null);
            }
        }

        foreach (var path in desktopPaths)
        {
            if (byPath.TryGetValue(path, out var known) && !known.Archived)
            {
                // 桌面文件同时被分区引用：文件确实还在桌面，按桌面处理并保留分区名。
                byPath[path] = known with { Source = AiCandidateSource.Desktop };
                continue;
            }

            if (byPath.ContainsKey(path)) continue;

            byPath[path] = new AiCandidate(
                path, AiCandidate.NameOf(path), path, AiCandidateSource.Desktop, Archived: false,
                PanelName: null, ShortcutTarget: null, Selectable: true, Unavailable: null);
        }

        if (exists is not null)
        {
            foreach (var (path, item) in byPath.ToArray())
            {
                if (!item.Selectable || exists(path)) continue;
                byPath[path] = item with { Selectable = false, Unavailable = "找不到这个项目，可能需要重新扫描桌面。" };
            }
        }

        return new AiCandidateSet([.. byPath.Values], [.. panels.Select(panel => panel.Name)]);
    }

    /// <summary>
    /// 只有仍在桌面的文件才需要搬进收纳；已收纳项只换引用，桌面外的引用永不移动原文件。
    /// 不可选的项目（文件已找不到）一律保持原状，避免把失败当成搬移。
    /// canArchive 为 false 表示目标不在个人桌面这一层（例如演示路径），此时只建立引用。
    /// </summary>
    public static AiCandidateAction Decide(AiCandidate candidate, bool selected, bool canArchive = true) =>
        !selected || !candidate.Selectable ? AiCandidateAction.Keep
        : candidate.Archived ? AiCandidateAction.Regroup
        : candidate.Source == AiCandidateSource.Desktop ? (canArchive ? AiCandidateAction.Archive : AiCandidateAction.Reference)
        : AiCandidateAction.Reference;
}

/// <summary>「取消所有分区并恢复桌面」的一次性摘要，用于同页确认。</summary>
public sealed record AiResetSummary(int Panels, int Restored, int ReferencesOnly)
{
    public static readonly AiResetSummary Empty = new(0, 0, 0);

    public int Total => Panels + Restored + ReferencesOnly;

    public string Describe() => Panels == 0 && Restored == 0 && ReferencesOnly == 0
        ? "当前没有分区，也没有收纳记录。"
        : $"将移除 {Panels} 个分区，把 {Restored} 个已收纳项目恢复到桌面，" +
          (ReferencesOnly == 0 ? "没有仅移除引用的项目。" : $"另有 {ReferencesOnly} 个引用会直接消失，原文件保持不动。");
}

/// <summary>由分区与收纳记录算出摘要；不读磁盘，可在测试中直接验证计数。</summary>
public static class AiReset
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    public static AiResetSummary Summarize(IReadOnlyList<AiCandidatePanel> panels, IReadOnlyList<AiCandidateArchive> archive)
    {
        var stored = archive.Select(item => item.StoredPath).ToHashSet(Paths);
        var references = panels.SelectMany(panel => panel.Paths).Distinct(Paths).ToArray();
        return new AiResetSummary(panels.Count, stored.Count, references.Count(path => !stored.Contains(path)));
    }
}
