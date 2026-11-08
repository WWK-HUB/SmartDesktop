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
    // 复用你刚才写的分类器
    private readonly OfflineRuleClassifier _classifier = new();

    public Task<Result<CategoryAssignment[]>> ClassifyAsync(DesktopSnapshot snapshot,
        CategoryAssignment[] overrides, ClassificationOptions options, CancellationToken cancellationToken = default)
    {
        var assignments = new List<CategoryAssignment>();
        foreach (var item in snapshot.Items)
        {
            // 查找是否有外部传入的人工覆盖分类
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

        // 1. 检查 Region 越界
        foreach (var region in template.Regions)
        {
            if (region.Col < 0 || region.Row < 0 ||
                region.Col + region.Width > snapshot.Grid.Columns ||
                region.Row + region.Height > snapshot.Grid.Rows)
            {
                blockingIssues.Add($"区域越界: 类别 {region.CategoryId} 超出 {snapshot.Grid.Columns}x{snapshot.Grid.Rows} 网格边界");
            }
        }

        // 2. 检查 Region 重叠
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

        // 如果已经发现了越界或重叠，直接返回 Blocked
        if (blockingIssues.Any())
        {
            return Task.FromResult(Result<LayoutPlan>.Success(new LayoutPlan(
                Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint, template.Mode,
                targetCells.ToArray(), zones.ToArray(), PlanStatus.Blocked, blockingIssues.ToArray(),
                Array.Empty<string>(), "Digest-Blocked", template.LockedPersistentKeys)));
        }

        // 3. 映射 assignments 提高查找速度
        var assignmentMap = assignments?.ToDictionary(a => a.ItemId, a => a) ?? new Dictionary<string, CategoryAssignment>();
        var occupiedCells = new HashSet<Cell>();

        // 4. 处理锁定项（锁定项必须在原位置）
        var lockedItems = snapshot.Items.Where(i =>
            template.LockedPersistentKeys.Contains(i.PersistentKey) || !i.Movable).ToList();

        foreach (var locked in lockedItems)
        {
            // 直接判断是否为 null 即可
            if (locked.CurrentCell != null)
            {
                occupiedCells.Add(locked.CurrentCell);
                targetCells.Add(new TargetCell(locked.ItemId, locked.CurrentCell));
            }
        }

        // 5. 按类别顺序，确定性分配位置（先行后列）
        foreach (var categoryId in template.CategoryOrder)
        {
            var region = template.Regions.FirstOrDefault(r => r.CategoryId == categoryId);
            if (region == null) continue;

            // 找出属于该类别的物品，按 ItemId 排序保证确定性
            var itemsInCategory = snapshot.Items
                .Where(item =>
                    !lockedItems.Contains(item) &&
                    assignmentMap.TryGetValue(item.ItemId, out var assign) &&
                    assign.CategoryId == categoryId)
                .OrderBy(item => item.ItemId)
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
                    if (occupiedCells.Contains(cell)) continue;

                    var itemToPlace = itemsInCategory[currentItemIndex];
                    targetCells.Add(new TargetCell(itemToPlace.ItemId, cell));
                    occupiedCells.Add(cell);
                    currentItemIndex++;
                }
            }

            // 记录区域可视化信息
            zones.Add(new Zone(Guid.NewGuid().ToString("N"), categoryId, categoryId,
                region.Col, region.Row, region.Width, region.Height, true));
        }

        // 如果有容量问题，再次阻断
        if (blockingIssues.Any())
        {
            return Task.FromResult(Result<LayoutPlan>.Success(new LayoutPlan(
                Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint, template.Mode,
                targetCells.ToArray(), zones.ToArray(), PlanStatus.Blocked, blockingIssues.ToArray(),
                Array.Empty<string>(), "Digest-Blocked", template.LockedPersistentKeys)));
        }

        // 6. 返回成功的布局计划
        var digest = $"plan-{snapshot.SnapshotId}-{targetCells.Count}"; // 简易摘要
        var plan = new LayoutPlan(
            Guid.NewGuid(),
            snapshot.SnapshotId,
            snapshot.Fingerprint,
            template.Mode,
            targetCells.ToArray(),
            zones.ToArray(),
            PlanStatus.Valid, // 只有全部通过才是 Valid
            Array.Empty<string>(),
            Array.Empty<string>(),
            digest,
            template.LockedPersistentKeys
        );

        return Task.FromResult(Result<LayoutPlan>.Success(plan));
    }

    // 判断两个矩形区域是否重叠
    private bool IsOverlap(Region a, Region b)
    {
        return a.Col < b.Col + b.Width &&
               a.Col + a.Width > b.Col &&
               a.Row < b.Row + b.Height &&
               a.Row + a.Height > b.Row;
    }
}
