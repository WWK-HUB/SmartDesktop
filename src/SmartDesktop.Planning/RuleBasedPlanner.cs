using SmartDesktop.Contracts;

namespace SmartDesktop.Planning;

/// <summary>Offline rules and bounded deterministic rectangle planning; never invokes Shell.</summary>
public sealed class RuleBasedPlanner : IPlanner
{
    private readonly OfflineRuleClassifier _classifier = new();
    public Task<Result<CategoryAssignment[]>> ClassifyAsync(DesktopSnapshot snapshot,
        CategoryAssignment[] overrides, ClassificationOptions options, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (snapshot?.Items is null || options?.UserRules is null || overrides is null ||
            snapshot.Items.Any(i => i is null || string.IsNullOrWhiteSpace(i.ItemId)) ||
            snapshot.Items.Select(i => i.ItemId).Distinct(StringComparer.Ordinal).Count() != snapshot.Items.Length ||
            overrides.Any(a => a is null || !snapshot.Items.Any(i => i.ItemId == a.ItemId) ||
                string.IsNullOrWhiteSpace(a.CategoryId) || !Enum.IsDefined(a.Source)) ||
            overrides.Select(a => a.ItemId).Distinct(StringComparer.Ordinal).Count() != overrides.Length ||
            options.UserRules.Any(r => r is null || string.IsNullOrWhiteSpace(r.Pattern) || string.IsNullOrWhiteSpace(r.CategoryId)))
            return Task.FromResult(Result<CategoryAssignment[]>.Failure(ErrorCodes.PlanBlocked, "分类输入重复、缺失或规则无效。"));
        var map = overrides.ToDictionary(a => a.ItemId, StringComparer.Ordinal);
        var assignments = new List<CategoryAssignment>();
        foreach (var item in snapshot.Items.OrderBy(i => i.ItemId, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            map.TryGetValue(item.ItemId, out var supplied);
            var result = _classifier.Classify(item, options, supplied?.Source == AssignmentSource.Manual ? supplied.CategoryId : null);
            if (result.Source == AssignmentSource.Unclassified && item.Kind != ItemKind.Unsupported &&
                options.AiEnabled && supplied?.Source == AssignmentSource.Ai) result = supplied with { Confirmed = false };
            assignments.Add(result);
        }
        return Task.FromResult(Result<CategoryAssignment[]>.Success([.. assignments]));
    }

    /// <summary>Classifies persisted preferences against a verified snapshot and reports rejected identities.</summary>
    public Task<Result<OverrideResolution>> ClassifyWithPreferencesAsync(DesktopSnapshot snapshot,
        ManualOverrideSet overrides, UserRuleSet rules, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var validRules = PreferenceGuard.Validate(rules);
        if (!validRules.Ok)
            return Task.FromResult(Result<OverrideResolution>.Failure(validRules.Code, validRules.Message));

        var resolved = PreferenceGuard.Resolve(overrides, snapshot);
        if (!resolved.Ok)
            return Task.FromResult(resolved);

        var resolution = resolved.Data!;
        var manual = resolution.Assignments.ToDictionary(a => a.ItemId, StringComparer.Ordinal);
        var enabled = rules.Rules.Where(r => r.Enabled).OrderBy(r => r.Priority)
            .ThenBy(r => r.RuleId.ToString("N"), StringComparer.Ordinal).ToArray();
        var assignments = new List<CategoryAssignment>(snapshot.Items.Length);
        foreach (var item in snapshot.Items.OrderBy(i => i.ItemId, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (manual.TryGetValue(item.ItemId, out var assignment))
            {
                assignments.Add(assignment);
                continue;
            }

            var rule = item.Kind == ItemKind.Unsupported ? null : enabled.FirstOrDefault(r => r.MatchKind switch
            {
                RuleMatchKind.ExactName => string.Equals(item.DisplayName, r.Pattern, StringComparison.OrdinalIgnoreCase),
                RuleMatchKind.Keyword => item.DisplayName.Contains(r.Pattern, StringComparison.OrdinalIgnoreCase),
                RuleMatchKind.Extension => string.Equals(item.Metadata?.Extension, r.Pattern, StringComparison.OrdinalIgnoreCase),
                _ => false
            });
            assignments.Add(rule is null
                ? _classifier.Classify(item, new ClassificationOptions(false, []))
                : new CategoryAssignment(item.ItemId, rule.CategoryId, AssignmentSource.UserRule,
                    $"匹配用户规则 {rule.RuleId:N}（优先级 {rule.Priority}）：{rule.Pattern}", false));
        }
        return Task.FromResult(Result<OverrideResolution>.Success(resolution with { Assignments = [.. assignments] }));
    }

    public Task<Result<LayoutPlan>> CreatePlanAsync(DesktopSnapshot snapshot, CategoryAssignment[] assignments,
        LayoutTemplate template, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreatePlan(snapshot, assignments, template, cancellationToken));
    }

    private static Result<LayoutPlan> CreatePlan(DesktopSnapshot snapshot, CategoryAssignment[] assignments,
        LayoutTemplate template, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(template);
        var locks = template.LockedPersistentKeys ?? [];
        var warnings = new List<string> { $"模板：{template.TemplateId}" };
        Result<LayoutPlan> Finish(string? error, IEnumerable<TargetCell>? targets = null, IEnumerable<Zone>? zones = null)
            => Result<LayoutPlan>.Success(ContractJson.Seal(new LayoutPlan(Guid.NewGuid(), snapshot.SnapshotId,
                snapshot.Fingerprint, Enum.IsDefined(template.Mode) ? template.Mode : LayoutMode.Native, error is null ? [.. targets ?? []] : [],
                error is null ? [.. zones ?? []] : [], error is null ? PlanStatus.Valid : PlanStatus.Blocked,
                error is null ? [] : [error], [.. warnings], "", locks.Order(StringComparer.Ordinal).ToArray())));
        if (template.SchemaVersion != ContractVersion.Schema || !Enum.IsDefined(template.Mode) ||
            template.CategoryOrder is null || template.Regions is null || template.LockedPersistentKeys is null ||
            template.CategoryOrder.Any(string.IsNullOrWhiteSpace) ||
            template.CategoryOrder.Distinct(StringComparer.Ordinal).Count() != template.CategoryOrder.Length ||
            locks.Any(string.IsNullOrWhiteSpace) || locks.Distinct(StringComparer.Ordinal).Count() != locks.Length)
            return Finish("模板版本、模式、类别或锁定键无效。");
        var grid = snapshot.Grid;
        if (grid?.Display is null || snapshot.Items is null || snapshot.SchemaVersion != ContractVersion.Schema ||
            !snapshot.CanWrite || !grid.Calibrated || grid.Origin is null || grid.SpacingX <= 0 || grid.SpacingY <= 0 ||
            grid.Columns <= 0 || grid.Rows <= 0 || (long)grid.Columns * grid.Rows > 10000 ||
            grid.Display.MonitorCount != 1 || grid.Display.AutoArrange || !grid.Display.IconsVisible)
            return Finish("扫描不完整、网格未标定或超出规划上限（10000格）。");
        bool Inside(Cell cell) => cell.Col >= 0 && cell.Row >= 0 && cell.Col < grid.Columns && cell.Row < grid.Rows;
        if (snapshot.Items.Any(i => i is null || string.IsNullOrWhiteSpace(i.ItemId) || !Enum.IsDefined(i.Kind) ||
                i.CurrentCell is null || !Inside(i.CurrentCell)) ||
            snapshot.Items.Select(i => i.ItemId).Distinct(StringComparer.Ordinal).Count() != snapshot.Items.Length ||
            snapshot.Items.Select(i => i.CurrentCell).Distinct().Count() != snapshot.Items.Length)
            return Finish("源图标身份重复、格点缺失、重叠或越界。");
        if (snapshot.Fingerprint != ContractJson.ComputeFingerprint(snapshot)) return Finish("源快照指纹不一致。");
        if (assignments is null || assignments.Any(a => a is null || string.IsNullOrWhiteSpace(a.CategoryId) ||
                !Enum.IsDefined(a.Source) || !snapshot.Items.Any(i => i.ItemId == a.ItemId)) ||
            assignments.Select(a => a.ItemId).Distinct(StringComparer.Ordinal).Count() != assignments.Length)
            return Finish("分类存在重复、无效或未知的图标身份。");
        foreach (var key in locks)
            if (snapshot.Items.Count(i => i.PersistentKey == key) != 1) return Finish("锁定身份缺失或不唯一。");
        foreach (var region in template.Regions)
            if (region is null || string.IsNullOrWhiteSpace(region.CategoryId) || region.Width <= 0 || region.Height <= 0 ||
                region.Col < 0 || region.Row < 0 || (long)region.Col + region.Width > grid.Columns ||
                (long)region.Row + region.Height > grid.Rows) return Finish("区域越界或尺寸无效。");
        if (template.Regions.Select(r => r.CategoryId).Distinct(StringComparer.Ordinal).Count() != template.Regions.Length)
            return Finish("同一类别的区域重复。");
        for (var a = 0; a < template.Regions.Length; a++)
            for (var b = a + 1; b < template.Regions.Length; b++)
                if (Overlap(template.Regions[a], template.Regions[b])) return Finish("区域重叠。");
        var map = assignments.ToDictionary(a => a.ItemId, StringComparer.Ordinal);
        bool Unclassified(DesktopItem i) => !map.TryGetValue(i.ItemId, out var a) ||
            a.Source == AssignmentSource.Unclassified || a.CategoryId.Equals("unclassified", StringComparison.OrdinalIgnoreCase) ||
            a.Source == AssignmentSource.Ai && !a.Confirmed;
        bool Fixed(DesktopItem i) => !i.Movable || i.Kind == ItemKind.Unsupported || Unclassified(i) ||
            i.PersistentKey is not null && locks.Contains(i.PersistentKey, StringComparer.Ordinal);
        var reserved = snapshot.Items.Where(Fixed).Select(i => i.CurrentCell!).ToHashSet();
        var targets = snapshot.Items.Where(Fixed).Select(i => new TargetCell(i.ItemId, i.CurrentCell!)).ToList();
        var categoryIds = snapshot.Items.Where(i => !Unclassified(i)).Select(i => map[i.ItemId].CategoryId)
            .Concat(template.Regions.Select(r => r.CategoryId)).ToHashSet(StringComparer.Ordinal);
        var categories = template.CategoryOrder.Where(categoryIds.Contains)
            .Concat(categoryIds.Except(template.CategoryOrder, StringComparer.Ordinal).Order(StringComparer.Ordinal)).ToArray();
        warnings.Add("分类顺序：" + string.Join(",", categories));
        var usedRegions = new List<Region>();
        var zones = new List<Zone>();
        foreach (var category in categories)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var members = snapshot.Items.Where(i => !Unclassified(i) && map[i.ItemId].CategoryId == category).ToArray();
            var moving = members.Where(i => !Fixed(i)).OrderBy(i => i.CurrentCell!.Row).ThenBy(i => i.CurrentCell!.Col)
                .ThenBy(i => i.DisplayName, StringComparer.Ordinal).ThenBy(i => i.ItemId, StringComparer.Ordinal).ToArray();
            var fixedItems = members.Where(Fixed).ToArray();
            var region = template.Regions.FirstOrDefault(r => r.CategoryId == category);
            if (region is null)
            {
                // Bound exhaustive scoring before enumeration; never publish a partial search result.
                var count = (long)grid.Columns * (grid.Columns + 1) / 2 * grid.Rows * (grid.Rows + 1) / 2;
                if (count > 1000000) return Finish($"类别 {category} 自动候选超过1000000个，请指定矩形区域。");
                var obstacles = usedRegions.Concat(template.Regions.Where(r => r.CategoryId != category)).ToArray();
                region = PickRectangle(category, moving, fixedItems, reserved, obstacles, grid, cancellationToken);
            }
            if (region is null) return Finish($"类别 {category} 没有满足容量、固定项和区域约束的矩形。");
            if (fixedItems.Any(i => !Contains(region, i.CurrentCell!))) return Finish($"锁定或固定项位于类别 {category} 的区域外。");
            if (usedRegions.Any(r => Overlap(region, r))) return Finish($"类别 {category} 区域重叠。");
            var slots = Cells(region).Where(c => !reserved.Contains(c)).Take(moving.Length).ToArray();
            if (slots.Length < moving.Length) return Finish($"容量超限: 类别 {category} 缺少 {moving.Length - slots.Length} 格（已扣除固定占位）。");
            for (var i = 0; i < moving.Length; i++)
            {
                targets.Add(new TargetCell(moving[i].ItemId, slots[i]));
                reserved.Add(slots[i]);
            }
            usedRegions.Add(region);
            if (template.Mode == LayoutMode.Zones)
                zones.Add(new Zone($"Z{zones.Count + 1}", category, category, region.Col, region.Row, region.Width, region.Height, true));
        }
        var orderedTargets = targets.OrderBy(t => t.ItemId, StringComparer.Ordinal).ToArray();
        var result = Finish(null, orderedTargets, zones);
        var valid = PlanGuard.Validate(snapshot, result.Data!);
        if (!valid.Ok) return Finish(valid.Message);

        var currentCells = snapshot.Items.ToDictionary(i => i.ItemId, i => i.CurrentCell, StringComparer.Ordinal);
        var moved = orderedTargets.Count(target => currentCells[target.ItemId] != target.Cell);
        warnings.Add($"拟移动 {moved} 项 / 共 {orderedTargets.Length} 项");
        return Finish(null, orderedTargets, zones);
    }

    private static Region? PickRectangle(string category, DesktopItem[] moving, DesktopItem[] fixedItems,
        HashSet<Cell> reserved, Region[] obstacles, DesktopGrid grid, CancellationToken cancellationToken)
    {
        Region? best = null;
        (long Distance, long Spare, int Shape, int Row, int Col, int Width, int Height)? bestScore = null;
        for (var row = 0; row < grid.Rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var col = 0; col < grid.Columns; col++)
                for (var width = 1; width <= grid.Columns - col; width++)
                    for (var height = 1; height <= grid.Rows - row; height++)
                    {
                        var region = new Region(category, col, row, width, height);
                        if ((long)width * height < moving.Length + fixedItems.Length || obstacles.Any(r => Overlap(region, r)) ||
                            fixedItems.Any(i => !Contains(region, i.CurrentCell!))) continue;
                        var available = (long)width * height - reserved.Count(c => Contains(region, c));
                        if (available < moving.Length) continue;
                        // Manhattan distance to the nearest rectangle cell is the movement estimate.
                        var distance = moving.Sum(i => (long)Math.Abs(i.CurrentCell!.Col - Math.Clamp(i.CurrentCell.Col, col, col + width - 1)) +
                            Math.Abs(i.CurrentCell.Row - Math.Clamp(i.CurrentCell.Row, row, row + height - 1)));
                        var score = (distance, (long)width * height - moving.Length - fixedItems.Length, Math.Abs(width - height), row, col, width, height);
                        if (bestScore is null || score.CompareTo(bestScore.Value) < 0) (best, bestScore) = (region, score);
                    }
        }
        return best;
    }
    private static IEnumerable<Cell> Cells(Region region)
    {
        for (var row = region.Row; row < region.Row + region.Height; row++)
            for (var col = region.Col; col < region.Col + region.Width; col++) yield return new Cell(col, row);
    }
    private static bool Contains(Region r, Cell c) => c.Col >= r.Col && c.Row >= r.Row && c.Col < (long)r.Col + r.Width && c.Row < (long)r.Row + r.Height;
    private static bool Overlap(Region a, Region b) => a.Col < (long)b.Col + b.Width && b.Col < (long)a.Col + a.Width && a.Row < (long)b.Row + b.Height && b.Row < (long)a.Row + a.Height;
}
