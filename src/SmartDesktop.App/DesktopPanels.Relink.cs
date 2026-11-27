using System.IO;

namespace SmartDesktop.App;

internal sealed class DesktopRelinkRow(string source, string? target, string status)
{
    public string Source { get; } = source;
    public string? Target { get; } = target;
    public string Status { get; } = status;
    public bool CanApply => Target is not null;
    public bool Selected { get; set; } = target is not null;
}

internal sealed partial class DesktopPanels
{
    internal void OpenRelink(string path)
    {
        OpenManager();
        _manager.BeginRelink(path);
    }

    private IEnumerable<string> RelinkSources() => _panels.SelectMany(panel => panel.Paths)
        .Concat(_archive.Items.Select(item => item.ReplacementPath ?? item.StoredPath)).Distinct(Paths);

    internal DesktopRelinkRow PreviewRelink(string input, string proposed)
    {
        var source = DesktopPanelStore.LocalPath(input);
        var target = DesktopPanelStore.LocalPath(proposed);
        if (source is null || !RelinkSources().Contains(source, Paths))
            return new(input, null, "此路径已不属于任何分区或恢复记录");
        return MatchRelink(source, target, DesktopItemAvailability.Read(source));
    }

    private DesktopRelinkRow MatchRelink(string source, string? target, DesktopItemAvailability availability)
    {
        // A shortcut file can exist while its target is broken. For a single explicit replacement
        // keep the shortcut itself intact and let the user choose another item.
        if (availability is not { Access: DesktopItemAccess.Missing } && availability.Kind != DesktopItemKind.Shortcut)
            return new(source, null, availability.Available ? "原位置仍可用" : "暂时无法访问原路径");
        if (target is null || Paths.Equals(source, target) || DesktopItemAvailability.Read(target) is not { Available: true } availableTarget)
            return new(source, null, "需要另一个可访问的本机文件或文件夹");
        if (_archive.Items.Any(item => Paths.Equals(item.StoredPath, target)))
            return new(source, null, "目标已属于另一条收纳记录");
        if (availability.Kind == DesktopItemKind.Shortcut && availableTarget.Kind == DesktopItemKind.Folder)
            return new(source, null, "请为快捷方式选择一个文件");
        return new(source, target, "待确认");
    }

    internal DesktopRelinkRow[] PreviewRelinkDirectory(string oldInput, string newInput)
    {
        var oldRoot = DesktopPanelStore.LocalPath(oldInput) ?? throw new IOException("请输入原目录的本机绝对路径。");
        var newRoot = DesktopPanelStore.LocalPath(newInput) ?? throw new IOException("请输入新目录的本机绝对路径。");
        if (!Directory.Exists(newRoot) || Paths.Equals(oldRoot, newRoot))
            throw new IOException("请选择另一个可访问的目录。");
        var rows = new List<DesktopRelinkRow>();
        foreach (var source in RelinkSources().OrderBy(path => path, Paths))
        {
            var relative = Path.GetRelativePath(oldRoot, source);
            if (relative == ".." || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                Path.IsPathRooted(relative) || DesktopItemAvailability.Read(source) is not { Access: DesktopItemAccess.Missing } availability)
                continue;
            var target = relative == "." ? newRoot : Path.Combine(newRoot, relative);
            var row = MatchRelink(source, target, availability);
            rows.Add(row.CanApply ? row : new DesktopRelinkRow(source, null, $"未匹配 · {row.Status}"));
        }
        return [.. rows];
    }

    internal string? ApplyRelink(IEnumerable<DesktopRelinkRow> selection, long revision)
    {
        if (revision != Revision) return "分区记录已经变化。请重新预览。";
        var replacements = new Dictionary<string, string>(Paths);
        foreach (var row in selection)
        {
            if (row.Target is null) continue;
            var latest = PreviewRelink(row.Source, row.Target);
            if (!latest.CanApply) return $"「{Path.GetFileName(row.Source)}」的状态已变化。请重新预览。";
            if (!replacements.TryAdd(latest.Source, latest.Target!)) return "预览包含重复的原路径。";
        }
        if (replacements.Count == 0) return "请至少勾选一个有效匹配。";
        if (replacements.Values.Distinct(Paths).Count() != replacements.Count)
            return "多个原项目指向同一个目标，请只勾选其中一项。";
        var panels = Retarget(_panels, replacements);
        return SavePanels(panels, updated => _archive.Relink(updated, replacements));
    }
}
