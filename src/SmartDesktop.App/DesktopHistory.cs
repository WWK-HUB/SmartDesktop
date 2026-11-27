using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartDesktop.App;

internal sealed record DesktopPanelChange(DesktopPanel? Before, DesktopPanel? After)
{
    internal Guid Id => (After ?? Before)!.Id;
}

internal sealed record DesktopHistoryEntry(Guid Id, DateTimeOffset When, string Title,
    DesktopPanelChange[] Changes, Guid[] BeforeOrder, ArchivedDesktopItem[] Archived, bool Undone = false)
{
    [JsonIgnore] public string TimeText => When.ToLocalTime().ToString("MM-dd HH:mm");
    [JsonIgnore] public bool CanUndo => !Undone;
    [JsonIgnore] public string Detail => $"{Changes.Length} 个分区" +
        (Archived.Length == 0 ? "" : $" · 收纳 {Archived.Length} 个快捷方式") + (Undone ? " · 已撤销" : "");
    [JsonIgnore] public IEnumerable<string> AffectedPanels => Changes.Select(Describe);

    private static string Describe(DesktopPanelChange change)
    {
        var paths = StringComparer.OrdinalIgnoreCase;
        var before = change.Before?.Paths ?? [];
        var after = change.After?.Paths ?? [];
        var added = after.Except(before, paths).ToArray();
        var removed = before.Except(after, paths).ToArray();
        var description = $"{(change.After ?? change.Before)!.Name}  ·  {before.Length} → {after.Length} 项";
        if (change.Before is null) description += "（新建）";
        if (change.After is null) description += "（移除）";
        if (added.Length > 0) description += "\n移入  " + string.Join("、", added.Select(PanelPresentation.Name));
        if (removed.Length > 0) description += "\n移出  " + string.Join("、", removed.Select(PanelPresentation.Name));
        if (added.Length == 0 && removed.Length == 0 && !before.SequenceEqual(after, paths))
            description += "\n新顺序  " + string.Join(" → ", after.Select(PanelPresentation.Name));
        return description;
    }
}

internal static class DesktopHistory
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    internal const int Limit = 30;
    private const int ByteLimit = 3 * 1024 * 1024;

    internal static DesktopHistoryEntry[] Read(DesktopHistoryEntry[]? entries) => entries is null ? [] :
        [.. entries.Where(Valid).DistinctBy(entry => entry.Id).Take(Limit)];

    private static bool Valid(DesktopHistoryEntry? entry) =>
        entry is { Title.Length: > 0 and <= 48, Changes.Length: > 0 and <= DesktopPanelStore.MaxPanels,
            BeforeOrder.Length: <= DesktopPanelStore.MaxPanels + 32, Archived: not null } && entry.Id != Guid.Empty &&
        entry.Changes.All(change => change is not null && (change.Before is not null || change.After is not null) &&
            (change.Before is null || DesktopPanelStore.ValidPanel(change.Before)) &&
            (change.After is null || DesktopPanelStore.ValidPanel(change.After)) &&
            (change.Before is null || change.After is null || change.Before.Id == change.After.Id)) &&
        entry.Changes.Select(change => change.Id).Distinct().Count() == entry.Changes.Length &&
        entry.Archived.All(item => item is not null && DesktopPanelStore.LocalPath(item.OriginalPath) is not null &&
            DesktopPanelStore.LocalPath(item.StoredPath) is not null);

    internal static DesktopHistoryEntry[]? Append(DesktopPanelState state, DesktopPanel[] next,
        ArchivedDesktopItem[] archived, string title)
    {
        var before = state.Panels.ToDictionary(panel => panel.Id);
        var after = next.ToDictionary(panel => panel.Id);
        var changes = before.Keys.Concat(after.Keys).Distinct()
            .Select(id => new DesktopPanelChange(before.GetValueOrDefault(id), after.GetValueOrDefault(id)))
            .Where(change => !SameGrouping(change.Before, change.After)).ToArray();
        if (changes.Length == 0) return state.History;
        var entry = new DesktopHistoryEntry(Guid.NewGuid(), DateTimeOffset.UtcNow, title,
            changes, DesktopBoardOrder.Normalize(state.BoardOrder, state.Panels, state.Widgets ?? []), archived);
        var result = new List<DesktopHistoryEntry>();
        var size = 0;
        foreach (var current in new[] { entry }.Concat(state.History ?? []).Take(Limit))
        {
            size += JsonSerializer.SerializeToUtf8Bytes(current).Length;
            if (size > ByteLimit) break;
            result.Add(current);
        }
        if (result.Count == 0) throw new IOException("本次整理超出可撤销记录容量。请减少选中的项目后重试。");
        return [.. result];
    }

    internal static (DesktopPanel[] Panels, Guid[] Order) UndoLayout(DesktopPanelState state, DesktopHistoryEntry operation)
    {
        var current = state.Panels.ToDictionary(panel => panel.Id);
        foreach (var change in operation.Changes)
        {
            var panel = current.GetValueOrDefault(change.Id);
            if (!SameGrouping(panel, change.After))
                throw new IOException($"分区「{(change.After ?? change.Before)!.Name}」后来又有变动。请先处理冲突。");
            if (change.Before is not { } before) current.Remove(change.Id);
            else current[change.Id] = panel is null ? PanelPresentation.Normalize(before) : RestoreGrouping(panel, before);
        }
        var widgets = state.Widgets ?? [];
        var order = DesktopBoardOrder.Normalize(state.BoardOrder, state.Panels, widgets)
            .Where(id => current.ContainsKey(id) || widgets.Any(widget => widget.Id == id)).ToList();
        for (var i = 0; i < operation.BeforeOrder.Length; i++)
        {
            var id = operation.BeforeOrder[i];
            if (order.Contains(id) || !current.ContainsKey(id)) continue;
            var nextAnchor = operation.BeforeOrder.Skip(i + 1).FirstOrDefault(order.Contains);
            if (nextAnchor != Guid.Empty) order.Insert(order.IndexOf(nextAnchor), id);
            else
            {
                var previousAnchor = operation.BeforeOrder.Take(i).Reverse().FirstOrDefault(order.Contains);
                order.Insert(previousAnchor == Guid.Empty ? 0 : order.IndexOf(previousAnchor) + 1, id);
            }
        }
        var normalized = DesktopBoardOrder.Normalize(order.ToArray(), current.Values.ToArray(), widgets);
        return ([.. normalized.Where(current.ContainsKey).Select(id => current[id])], normalized);
    }

    private static bool SameGrouping(DesktopPanel? before, DesktopPanel? after) => before is null || after is null
        ? before is null && after is null
        : before.Name == after.Name && before.AiManaged == after.AiManaged && before.Paths.SequenceEqual(after.Paths, Paths);

    private static DesktopPanel RestoreGrouping(DesktopPanel current, DesktopPanel before)
    {
        var members = current.Paths.ToHashSet(Paths);
        return PanelPresentation.Normalize(current with
        {
            Name = before.Name,
            Paths = before.Paths,
            AiManaged = before.AiManaged,
            Pinned = [.. current.Pinned ?? [], .. (before.Pinned ?? []).Where(path => !members.Contains(path))],
            Recent = [.. current.Recent ?? [], .. (before.Recent ?? []).Where(item => item is { Path: not null } && !members.Contains(item.Path))]
        });
    }
}
