using SmartDesktop.Contracts;

namespace SmartDesktop.Planning;

public static class AiLayoutCompiler
{
    private const int CandidateLimit = 96;
    private const int SearchLimit = 20000;

    public static Result<LayoutTemplate> Compile(DesktopSnapshot source, LayoutTemplate original,
        CategoryAssignment[] assignments, AiGroup[] groups, CancellationToken ct)
    {
        var grid = source.Grid;
        if (grid.Columns <= 0 || grid.Rows <= 0 || (long)grid.Columns * grid.Rows > 10000)
            return Invalid("当前桌面没有可用的定位网格。");
        var rectangleCount = (long)grid.Columns * (grid.Columns + 1) / 2 * grid.Rows * (grid.Rows + 1) / 2;
        if (rectangleCount > 1000000) return Invalid("桌面区域候选过多，请在模板页手动指定区域。");

        var byItem = assignments.ToDictionary(a => a.ItemId, StringComparer.Ordinal);
        var reserved = source.Items.Where(item => IsFixed(item, byItem, original)).Select(i => i.CurrentCell).ToHashSet();
        var groupKeys = groups.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var activeKeys = assignments.Where(a => a.Source != AssignmentSource.Unclassified)
            .Select(a => a.CategoryId).ToHashSet(StringComparer.Ordinal);
        var regions = original.Regions.Where(r => !groupKeys.Contains(r.CategoryId) && activeKeys.Contains(r.CategoryId)).ToList();
        var candidates = new List<(AiGroup Group, Region[] Regions)>();
        foreach (var group in groups)
        {
            var members = source.Items.Where(i => byItem.TryGetValue(i.ItemId, out var a) && a.CategoryId == group.Key).ToArray();
            if (members.Length == 0) continue;
            var fixedMembers = members.Where(i => IsFixed(i, byItem, original)).ToArray();
            var movableCount = members.Length - fixedMembers.Length;
            var bounds = Bounds(group.Anchor, grid.Columns, grid.Rows);
            var matches = new PriorityQueue<Region, (long Move, int Space, int Row, int Col, int Width, int Height)>(
                Comparer<(long, int, int, int, int, int)>.Create((a, b) => b.CompareTo(a)));
            for (var row = bounds.Row; row < bounds.Row + bounds.Height; row++)
            {
                ct.ThrowIfCancellationRequested();
                for (var col = bounds.Col; col < bounds.Col + bounds.Width; col++)
                for (var height = 1; height <= bounds.Row + bounds.Height - row; height++)
                for (var width = 1; width <= bounds.Col + bounds.Width - col; width++)
                {
                    var region = new Region(group.Key, col, row, width, height);
                    if (width * height < members.Length || regions.Any(r => Overlap(r, region)) ||
                        fixedMembers.Any(i => !Contains(region, i.CurrentCell))) continue;
                    var available = width * height - reserved.Count(c => Contains(region, c));
                    if (available < movableCount) continue;
                    var distance = members.Sum(i => i.CurrentCell is { } c ?
                        (long)Math.Abs(c.Col - Math.Clamp(c.Col, col, col + width - 1)) +
                        Math.Abs(c.Row - Math.Clamp(c.Row, row, row + height - 1)) : 0L);
                    matches.Enqueue(region, (distance, available - movableCount, row, col, width, height));
                    if (matches.Count > CandidateLimit) matches.Dequeue();
                }
            }
            if (matches.Count == 0)
                return Invalid($"“{group.Label}”的指定位置放不下，或与固定图标冲突。请更改方位或将其设为自动。");
            var options = new List<Region>();
            while (matches.TryDequeue(out var region, out _)) options.Add(region);
            options.Reverse();
            candidates.Add((group, options.ToArray()));
        }

        var ordered = candidates.OrderBy(c => c.Regions.Length).ThenBy(c => c.Group.Key, StringComparer.Ordinal).ToArray();
        var steps = 0;
        bool Place(int index)
        {
            if (index == ordered.Length) return true;
            ct.ThrowIfCancellationRequested();
            foreach (var region in ordered[index].Regions)
            {
                if (++steps > SearchLimit) return false;
                if (regions.Any(other => Overlap(region, other))) continue;
                regions.Add(region);
                if (Place(index + 1)) return true;
                regions.RemoveAt(regions.Count - 1);
            }
            return false;
        }

        if (!Place(0)) return Invalid("当前方位组合找不到不重叠的区域。请将部分分组设为自动或调整原模板。");
        var order = groups.Select(g => g.Key).Concat(original.CategoryOrder).Distinct(StringComparer.Ordinal).ToArray();
        return Result<LayoutTemplate>.Success(original with { CategoryOrder = order, Regions = regions.ToArray() });
    }

    private static Result<LayoutTemplate> Invalid(string message) =>
        Result<LayoutTemplate>.Failure(ErrorCodes.PlanBlocked, message);

    private static bool IsFixed(DesktopItem item, Dictionary<string, CategoryAssignment> assignments, LayoutTemplate template) =>
        !item.Movable || item.Kind == ItemKind.Unsupported || !assignments.TryGetValue(item.ItemId, out var a) ||
        a.Source == AssignmentSource.Unclassified || a.CategoryId == "unclassified" ||
        (item.PersistentKey is not null && template.LockedPersistentKeys.Contains(item.PersistentKey, StringComparer.Ordinal));

    private static (int Col, int Row, int Width, int Height) Bounds(AiAnchor anchor, int width, int height)
    {
        var x = width / 2;
        var y = height / 2;
        var left = anchor is AiAnchor.Left or AiAnchor.TopLeft or AiAnchor.BottomLeft;
        var right = anchor is AiAnchor.Right or AiAnchor.TopRight or AiAnchor.BottomRight;
        var top = anchor is AiAnchor.Top or AiAnchor.TopLeft or AiAnchor.TopRight;
        var bottom = anchor is AiAnchor.Bottom or AiAnchor.BottomLeft or AiAnchor.BottomRight;
        return (right ? x : 0, bottom ? y : 0, left ? Math.Max(1, x) : right ? width - x : width,
            top ? Math.Max(1, y) : bottom ? height - y : height);
    }

    private static bool Contains(Region r, Cell? c) => c is not null &&
        c.Col >= r.Col && c.Row >= r.Row && c.Col < r.Col + r.Width && c.Row < r.Row + r.Height;

    private static bool Overlap(Region a, Region b) => a.Col < b.Col + b.Width && b.Col < a.Col + a.Width &&
        a.Row < b.Row + b.Height && b.Row < a.Row + a.Height;
}
