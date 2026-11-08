using System;
using System.Linq;
using System.Threading.Tasks;
using SmartDesktop.Contracts;
using Xunit;

namespace SmartDesktop.Planning.Tests;

public class C04_ExtremeTests
{
    private readonly RuleBasedPlanner _planner = new();

    private DesktopSnapshot CreateSnapshot(int cols, int rows, DesktopItem[] items)
    {
        var grid = new DesktopGrid(cols, rows, 96, 96, null,
            new DisplayInfo(1, 1920, 1080, 96, 96, "test", false, true), true);
        return new DesktopSnapshot(2, Guid.NewGuid(), DateTimeOffset.UtcNow,
            items, grid, "fingerprint", true, Array.Empty<string>());
    }

    [Fact]
    public async Task CreatePlanAsync_100Icons_DeterministicAndNoOverlap()
    {
        // 极端情况1：100 个图标输入，验证性能、稳定排序和无重叠
        var items = Enumerable.Range(1, 100).Select(i =>
            new DesktopItem($"I{i:D3}", $"Item-{i}", ItemKind.File, null, null, $"key-{i}", null, true)).ToArray();

        var snapshot = CreateSnapshot(20, 20, items); // 20x20 = 400 容量，足够放下 100 个
        var template = new LayoutTemplate("t", "T", LayoutMode.Zones,
            new[] { "Cat1" }, new[] { new Region("Cat1", 0, 0, 10, 10) }, Array.Empty<string>(), 2); // 容量 100

        var assignments = items.Select(i =>
            new CategoryAssignment(i.ItemId, "Cat1", AssignmentSource.Manual, "", true)).ToArray();

        // Act: 跑两次验证确定性
        var result1 = await _planner.CreatePlanAsync(snapshot, assignments, template);
        var result2 = await _planner.CreatePlanAsync(snapshot, assignments, template);

        // Assert: 安全解包，消除 CS8602 警告
        var data1 = result1.Data!;
        var data2 = result2.Data!;

        Assert.Equal(PlanStatus.Valid, data1.Status);
        Assert.Equal(100, data1.TargetCells.Length);

        // 验证绝对确定性（两次结果一模一样）
        for (int i = 0; i < 100; i++)
        {
            Assert.Equal(data1.TargetCells[i].ItemId, data2.TargetCells[i].ItemId);
            Assert.Equal(data1.TargetCells[i].Cell, data2.TargetCells[i].Cell);
        }

        // 验证没有两个图标被分配到了同一个格子（无重叠）
        var uniqueCells = data1.TargetCells.Select(t => t.Cell).Distinct().Count();
        Assert.Equal(100, uniqueCells);
    }

    [Fact]
    public async Task CreatePlanAsync_CultureInvariantSorting()
    {
        // 极端情况2：文化无关排序（大小写、特殊符号排序）
        var items = new[] {
            new DesktopItem("a", "a", ItemKind.File, null, null, "k1", null, true),
            new DesktopItem("A", "A", ItemKind.File, null, null, "k2", null, true),
            new DesktopItem("_", "_", ItemKind.File, null, null, "k3", null, true),
            new DesktopItem("1", "1", ItemKind.File, null, null, "k4", null, true)
        };
        var snapshot = CreateSnapshot(12, 8, items);
        var template = new LayoutTemplate("t", "T", LayoutMode.Zones,
            new[] { "Cat1" }, new[] { new Region("Cat1", 0, 0, 4, 1) }, Array.Empty<string>(), 2);
        var assignments = items.Select(i =>
            new CategoryAssignment(i.ItemId, "Cat1", AssignmentSource.Manual, "", true)).ToArray();

        var result = await _planner.CreatePlanAsync(snapshot, assignments, template);

        // Assert
        var data = result.Data!;
        // Ordinal 排序顺序：数字(1) < 大写字母(A) < 下划线(_) < 小写字母(a)
        // 这样分配的位置才是跨平台、跨语言绝对一致的
        var orderedIds = data.TargetCells.OrderBy(t => t.Cell.Col).Select(t => t.ItemId).ToArray();
        Assert.Equal("1", orderedIds[0]);
        Assert.Equal("A", orderedIds[1]);
        Assert.Equal("_", orderedIds[2]);
        Assert.Equal("a", orderedIds[3]);
    }

    [Fact]
    public async Task CreatePlanAsync_FullGridWithLockedItems_NoOverwrite()
    {
        // 极端情况3：满网格 + 多个锁定项，确保锁定项不被覆盖
        var items = new System.Collections.Generic.List<DesktopItem>();
        // 4个锁定项
        for (int i = 0; i < 4; i++)
        {
            items.Add(new DesktopItem($"L{i}", $"L{i}", ItemKind.File, new Cell(i, 0), null, $"lock-{i}", null, false));
        }
        // 4个普通项
        for (int i = 0; i < 4; i++)
        {
            items.Add(new DesktopItem($"N{i}", $"N{i}", ItemKind.File, null, null, $"norm-{i}", null, true));
        }

        var snapshot = CreateSnapshot(4, 2, items.ToArray()); // 区域容量刚好是 4x2=8
        var template = new LayoutTemplate("t", "T", LayoutMode.Zones,
            new[] { "Cat1" }, new[] { new Region("Cat1", 0, 0, 4, 2) },
            new[] { "lock-0", "lock-1", "lock-2", "lock-3" }, 2);

        var assignments = items.Select(i =>
            new CategoryAssignment(i.ItemId, "Cat1", AssignmentSource.Manual, "", true)).ToArray();

        var result = await _planner.CreatePlanAsync(snapshot, assignments, template);

        // Assert
        var data = result.Data!;
        Assert.Equal(PlanStatus.Valid, data.Status);
        Assert.Equal(8, data.TargetCells.Length);

        // 验证锁定项依然在原来的位置 (0,0), (1,0) 等
        var lockedTargets = data.TargetCells.Where(t => t.ItemId.StartsWith("L")).ToArray();
        Assert.Equal(4, lockedTargets.Length);
        Assert.Contains(lockedTargets, t => t.ItemId == "L0" && t.Cell.Col == 0 && t.Cell.Row == 0);
        Assert.Contains(lockedTargets, t => t.ItemId == "L1" && t.Cell.Col == 1 && t.Cell.Row == 0);
    }

    [Fact]
    public async Task CreatePlanAsync_EmptySnapshot_ReturnsValidPlan()
    {
        // 极端情况4：空数据防崩溃
        var snapshot = CreateSnapshot(12, 8, Array.Empty<DesktopItem>());
        var template = new LayoutTemplate("t", "T", LayoutMode.Zones,
            new[] { "Cat1" }, new[] { new Region("Cat1", 0, 0, 4, 4) }, Array.Empty<string>(), 2);

        var result = await _planner.CreatePlanAsync(snapshot, Array.Empty<CategoryAssignment>(), template);

        // Assert
        var data = result.Data!;
        Assert.Equal(PlanStatus.Valid, data.Status);
        Assert.Empty(data.TargetCells);
    }
}
