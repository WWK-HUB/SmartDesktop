using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SmartDesktop.Contracts;

namespace SmartDesktop.Planning;

/// <summary>C implements rules and deterministic layout here. Fixture planning lives in Mocks.</summary>
public sealed class RuleBasedPlanner : IPlanner
{
    private readonly OfflineRuleClassifier _classifier = new();

    public Task<Result<CategoryAssignment[]>> ClassifyAsync(DesktopSnapshot snapshot,
        CategoryAssignment[] overrides, ClassificationOptions options, CancellationToken cancellationToken = default)
    {
        var assignments = new List<CategoryAssignment>();
        foreach (var item in snapshot.Items)
        {
            var manualOverride = overrides?.FirstOrDefault(o => o.ItemId == item.ItemId);
            var result = _classifier.Classify(item, options, manualOverride?.CategoryId);
            assignments.Add(result);
        }
        return Task.FromResult(Result<CategoryAssignment[]>.Success(assignments.ToArray()));
    }

    public Task<Result<LayoutPlan>> CreatePlanAsync(DesktopSnapshot snapshot, CategoryAssignment[] assignments,
        LayoutTemplate template, CancellationToken cancellationToken = default)
    {
        var blockingIssues = new List<string>();
        var targetCells = new List<TargetCell>();
        var zones = new List<Zone>();

        // --- 1. Native 模式处理 ---
        // 如果是 Native 模式，说明依赖系统原生排列，不需要我们计算区域
        if (template.Mode == LayoutMode.Native)
        {
            // 在 Native 模式下，如果存在未锁定的项，通常建议直接返回 Blocked，或者空计划
            // 根据业务逻辑，这里我们允许通过，但不生成自定义目标位置
            var emptyPlan = new LayoutPlan(
                Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint, template.Mode,
                Array.Empty<TargetCell>(), Array.Empty<Zone>(), PlanStatus.Valid,
                Array.Empty<string>(), Array.Empty<string>(), "Digest-Native", template.LockedPersistentKeys);
            return Task.FromResult(Result<LayoutPlan>.Success(emptyPlan));
        }

        // --- 2. Zones 模式处理：区域与容量校验 ---
        foreach (var region in template.Regions)
        {
            if (region.Col < 0 || region.Row < 0 ||
                region.Col + region.Width > snapshot.Grid.Columns ||
                region.Row + region.Height > snapshot.Grid.Rows)
            {
                blockingIssues.Add($"区域越界: 类别 {region.CategoryId} 超出 {snapshot.Grid.Columns}x{snapshot.Grid.Rows} 网格边界");
            }
        }

        for (int i = 0; i < template.Regions.Length; i++)
        {
            for (int j = i + 1; j < template.Regions.Length; j++)
            {
                if (IsOverlap(template.Regions[i], template.Regions[j]))
                {
                    blockingIssues.Add($"区域重叠: 类别 {template.Regions[i].CategoryId} 和 {template.Regions[j].CategoryId} 有重叠");
                }
            }
        }

        if (blockingIssues.Any())
        {
            return Task.FromResult(Result<LayoutPlan>.Success(new LayoutPlan(
                Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint, template.Mode,
                Array.Empty<TargetCell>(), Array.Empty<Zone>(), PlanStatus.Blocked, blockingIssues.ToArray(),
                Array.Empty<string>(), "Digest-Blocked", template.LockedPersistentKeys)));
        }

        // --- 3. 锁定项处理 ---
        var assignmentMap = assignments?.ToDictionary(a => a.ItemId, a => a) ?? new Dictionary<string, CategoryAssignment>();
        var occupiedCells = new HashSet<Cell>();

        var lockedItems = snapshot.Items.Where(i =>
            template.LockedPersistentKeys.Contains(i.PersistentKey) || !i.Movable).ToList();

        foreach (var locked in lockedItems)
        {
            if (locked.CurrentCell != null)
            {
                occupiedCells.Add(locked.CurrentCell);
                targetCells.Add(new TargetCell(locked.ItemId, locked.CurrentCell));
            }
        }

        // --- 4. 确定性分配位置 ---
        foreach (var categoryId in template.CategoryOrder)
        {
            var region = template.Regions.FirstOrDefault(r => r.CategoryId == categoryId);
            if (region == null) continue;

            var itemsInCategory = snapshot.Items
                .Where(item =>
                    !lockedItems.Contains(item) &&
                    assignmentMap.TryGetValue(item.ItemId, out var assign) &&
                    assign.CategoryId == categoryId)
                                .OrderBy(item => item.ItemId, StringComparer.Ordinal)
                .ToList();

            int capacity = region.Width * region.Height;
            if (itemsInCategory.Count > capacity)
            {
                blockingIssues.Add($"容量超限: 类别 {categoryId} 需要 {itemsInCategory.Count} 个位置，但区域容量仅为 {capacity}");
                continue;
            }

            int currentItemIndex = 0;
            for (int r = 0; r < region.Height; r++)
            {
                for (int c = 0; c < region.Width; c++)
                {
                    if (currentItemIndex >= itemsInCategory.Count) break;

                    var cell = new Cell(region.Col + c, region.Row + r);

                    // 如果该位置被锁定项占用，跳过，寻找下一个空位
                    if (occupiedCells.Contains(cell)) continue;

                    var itemToPlace = itemsInCategory[currentItemIndex];
                    targetCells.Add(new TargetCell(itemToPlace.ItemId, cell));
                    occupiedCells.Add(cell);
                    currentItemIndex++;
                }
            }

            zones.Add(new Zone(Guid.NewGuid().ToString("N"), categoryId, categoryId,
                region.Col, region.Row, region.Width, region.Height, true));
        }

        if (blockingIssues.Any())
        {
            return Task.FromResult(Result<LayoutPlan>.Success(new LayoutPlan(
                Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint, template.Mode,
                Array.Empty<TargetCell>(), Array.Empty<Zone>(), PlanStatus.Blocked, blockingIssues.ToArray(),
                Array.Empty<string>(), "Digest-Blocked", template.LockedPersistentKeys)));
        }

        var digest = $"plan-{snapshot.SnapshotId}-{targetCells.Count}";
        var plan = new LayoutPlan(
            Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint, template.Mode,
            targetCells.ToArray(), zones.ToArray(), PlanStatus.Valid,
            Array.Empty<string>(), Array.Empty<string>(), digest, template.LockedPersistentKeys
        );

        return Task.FromResult(Result<LayoutPlan>.Success(plan));
    }

    private bool IsOverlap(Region a, Region b)
    {
        return a.Col < b.Col + b.Width &&
               a.Col + a.Width > b.Col &&
               a.Row < b.Row + b.Height &&
               a.Row + a.Height > b.Row;
    }
}
